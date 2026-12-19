using System.IO;
using NSubstitute;
using NuGet.Versioning;
using Shouldly;
using VatSysExtensions.Core;
using static VatSysExtensionHost.Tests.TestExtensions;

namespace VatSysExtensionHost.Tests;

// The tests do not start the extensions, because a start loads the assembly of the extension
public sealed class ExtensionLoaderTests : IDisposable
{
    readonly TemporaryDirectory _directory = new();
    readonly IErrorWindow _errorWindow = Substitute.For<IErrorWindow>();
    readonly ExtensionLoader _loader;

    public ExtensionLoaderTests()
    {
        _loader = new ExtensionLoader(
            _errorWindow,
            new ExtensionPackageCache(Path.Combine(_directory.Path, "Packages")),
            new ProfileManifestLoader(Path.Combine(_directory.Path, "ProfileManifests")));
    }

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Load_AddsTheExtension()
    {
        var extension = _loader.Load(WritePackage("a"));

        _loader.Extensions.ShouldBe(new[] { extension });
        extension.Id.ShouldBe("a");
        extension.State.ShouldBe(ExtensionState.Stopped);
        extension.Problem.ShouldBeNull();
        _loader.CanStart(extension).ShouldBeTrue();
    }

    [Fact]
    public void Load_RaisesChanged()
    {
        var changed = 0;
        _loader.Changed += (_, _) => changed++;

        _loader.Load(WritePackage("a"));

        changed.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Load_ManifestIsNotValid_ThrowsAndDoesNotAddTheExtension()
    {
        var path = CreatePackage(_directory.Path, (ExtensionManifest.FileName, "not json"));

        Should.Throw<InvalidDataException>(() => _loader.Load(path));

        _loader.Extensions.ShouldBeEmpty();
    }

    [Fact]
    public void Load_FileIsNotAPackage_ThrowsAndDoesNotAddTheExtension()
    {
        var path = _directory.WriteFile(Path.Combine("a", ExtensionManifest.FileName), ManifestJson("a"));

        Should.Throw<InvalidDataException>(() => _loader.Load(path));

        _loader.Extensions.ShouldBeEmpty();
    }

    [Fact]
    public void Load_ExtensionWithAMissingDependency_HasAProblemAndCannotStart()
    {
        var extension = _loader.Load(WritePackage("a", dependencies: ("b", "[1.0.0, )")));

        extension.Problem.ShouldNotBeNull().ShouldContain("It needs b");
        _loader.CanStart(extension).ShouldBeFalse();
        _errorWindow.Received(1).Show(Arg.Is<string>(m => m.Contains("Cannot start the extension a")));
        extension.Log.GetEntries(0).Entries.ShouldContain(e => e.Message.Contains("Cannot start"));
    }

    [Fact]
    public async Task Start_ExtensionWithAProblem_ThrowsWithTheProblem()
    {
        var extension = _loader.Load(WritePackage("a", dependencies: ("b", "[1.0.0, )")));

        var exception = await Should.ThrowAsync<InvalidOperationException>(() => _loader.Start(extension));

        exception.Message.ShouldContain(extension.Problem!);
        extension.State.ShouldBe(ExtensionState.Stopped);
    }

    [Fact]
    public void Load_TheMissingDependency_RemovesTheProblem()
    {
        var extension = _loader.Load(WritePackage("a", dependencies: ("b", "[1.0.0, )")));

        _loader.Load(WritePackage("b"));

        extension.Problem.ShouldBeNull();
        _loader.CanStart(extension).ShouldBeTrue();
    }

    [Fact]
    public void Load_AnotherExtension_DoesNotShowTheSameProblemAgain()
    {
        _loader.Load(WritePackage("a", dependencies: ("b", "[1.0.0, )")));

        _loader.Load(WritePackage("c"));

        _errorWindow.Received(1).Show(Arg.Any<string>());
    }

    [Fact]
    public async Task Unload_RemovesTheExtension()
    {
        var a = _loader.Load(WritePackage("a"));
        var b = _loader.Load(WritePackage("b"));

        await _loader.Unload(a);

        _loader.Extensions.ShouldBe(new[] { b });
    }

    [Fact]
    public async Task Unload_ADependency_GivesTheDependentAProblem()
    {
        var a = _loader.Load(WritePackage("a", dependencies: ("b", "[1.0.0, )")));
        var b = _loader.Load(WritePackage("b"));

        await _loader.Unload(b);

        a.Problem.ShouldNotBeNull().ShouldContain("It needs b");
        _loader.CanStart(a).ShouldBeFalse();
    }

    [Fact]
    public async Task Reload_ReplacesTheExtensionWithTheNewBuild()
    {
        var path = WritePackage("a", "1.0.0");
        var other = _loader.Load(WritePackage("other"));
        var old = _loader.Load(path);
        TestExtensions.WritePackage(path, (ExtensionManifest.FileName, ManifestJson("a", "1.1.0")));

        var reloaded = await _loader.Reload(old);

        reloaded.Version.ShouldBe(NuGetVersion.Parse("1.1.0"));
        _loader.Extensions.ShouldBe(new[] { other, reloaded });
    }

    [Fact]
    public async Task Reload_NewBuildHasADifferentId_ThrowsAndKeepsTheOldBuild()
    {
        var path = WritePackage("a");
        var old = _loader.Load(path);
        TestExtensions.WritePackage(path, (ExtensionManifest.FileName, ManifestJson("b")));

        await Should.ThrowAsync<InvalidOperationException>(() => _loader.Reload(old));

        _loader.Extensions.ShouldBe(new[] { old });
    }

    [Fact]
    public async Task Reload_NewBuildHasAMissingDependency_HasAProblem()
    {
        var path = WritePackage("a");
        var old = _loader.Load(path);
        TestExtensions.WritePackage(path, (ExtensionManifest.FileName, ManifestJson("a", "1.1.0", ("b", "[1.0.0, )"))));

        var reloaded = await _loader.Reload(old);

        reloaded.Problem.ShouldNotBeNull().ShouldContain("It needs b");
    }

    [Fact]
    public void Load_TwoVersions_BothCanStart()
    {
        var old = _loader.Load(WritePackage("a", "1.0.0"));
        var latest = _loader.Load(WritePackage("a", "2.0.0"));

        _loader.CanStart(old).ShouldBeTrue();
        _loader.CanStart(latest).ShouldBeTrue();
        _loader.HasActiveExtensionWithSameId(old).ShouldBeFalse();
    }

    [Fact]
    public void GetRunningDependents_NoExtensionRuns_ReturnsNothing()
    {
        var b = _loader.Load(WritePackage("b"));
        _loader.Load(WritePackage("a", dependencies: ("b", "[1.0.0, )")));

        _loader.GetRunningDependents(b).ShouldBeEmpty();
    }

    // Makes a package that contains the manifest, and returns its path
    string WritePackage(string id, string version = "1.0.0", params (string Id, string Range)[] dependencies)
    {
        return CreatePackage(_directory.Path, (ExtensionManifest.FileName, ManifestJson(id, version, dependencies)));
    }
}

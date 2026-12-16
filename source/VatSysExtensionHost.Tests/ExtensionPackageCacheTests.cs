using System.IO;
using System.IO.Compression;
using Shouldly;

namespace VatSysExtensionHost.Tests;

public sealed class ExtensionPackageCacheTests : IDisposable
{
    readonly TemporaryDirectory _packages = new();
    readonly TemporaryDirectory _cache = new();

    public void Dispose()
    {
        _packages.Dispose();
        _cache.Dispose();
    }

    [Fact]
    public void Extract_ValidPackage_ReturnsTheManifestInTheCache()
    {
        var packagePath = CreatePackage(
            ("extension.json", TestExtensions.ManifestJson("a")),
            ("lib/a.dll", "assembly"));
        var cache = new ExtensionPackageCache(_cache.Path);

        var manifestPath = cache.Extract(packagePath);

        manifestPath.ShouldStartWith(_cache.Path);
        Path.GetFileName(manifestPath).ShouldBe(ExtensionManifest.FileName);
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(manifestPath), "lib", "a.dll")).ShouldBe("assembly");
        ExtensionManifest.Read(manifestPath).Id.ShouldBe("a");
    }

    [Fact]
    public void Extract_SamePackageTwoTimes_UsesTheSameDirectory()
    {
        var packagePath = CreatePackage(("extension.json", TestExtensions.ManifestJson("a")));
        var cache = new ExtensionPackageCache(_cache.Path);

        var first = cache.Extract(packagePath);
        var second = cache.Extract(packagePath);

        second.ShouldBe(first);
    }

    [Fact]
    public void Extract_DifferentPackages_UseDifferentDirectories()
    {
        var cache = new ExtensionPackageCache(_cache.Path);

        var first = cache.Extract(CreatePackage(("extension.json", TestExtensions.ManifestJson("a", "1.0.0"))));
        var second = cache.Extract(CreatePackage(("extension.json", TestExtensions.ManifestJson("a", "2.0.0"))));

        second.ShouldNotBe(first);
    }

    [Fact]
    public void Extract_PackageHasNoManifestAtTheRoot_Throws()
    {
        var packagePath = CreatePackage(("a/extension.json", TestExtensions.ManifestJson("a")));
        var cache = new ExtensionPackageCache(_cache.Path);

        var exception = Should.Throw<InvalidDataException>(() => cache.Extract(packagePath));

        exception.Message.ShouldContain("has no extension.json at the root of the package");
    }

    [Fact]
    public void Extract_PackageHasAFileOutsideThePackage_Throws()
    {
        var packagePath = CreatePackage(
            ("extension.json", TestExtensions.ManifestJson("a")),
            ("../outside.txt", "outside"));
        var cache = new ExtensionPackageCache(_cache.Path);

        var exception = Should.Throw<InvalidDataException>(() => cache.Extract(packagePath));

        exception.Message.ShouldContain("which is outside the package");
        File.Exists(Path.Combine(_cache.Path, "outside.txt")).ShouldBeFalse();
    }

    [Fact]
    public void Extract_FileIsNotAZipFile_Throws()
    {
        var packagePath = _packages.WriteFile("a.vsext", "not a zip file");
        var cache = new ExtensionPackageCache(_cache.Path);

        var exception = Should.Throw<InvalidDataException>(() => cache.Extract(packagePath));

        exception.Message.ShouldContain("is not a valid extension package");
    }

    [Fact]
    public void RemoveUnused_RemovesOnlyTheOldDirectories()
    {
        var cache = new ExtensionPackageCache(_cache.Path);
        var used = Path.GetDirectoryName(cache.Extract(CreatePackage(("extension.json", TestExtensions.ManifestJson("a")))));
        var unused = Directory.CreateDirectory(Path.Combine(_cache.Path, "unused")).FullName;
        Directory.SetLastWriteTimeUtc(unused, DateTime.UtcNow.AddDays(-8));

        cache.RemoveUnused();

        Directory.Exists(used).ShouldBeTrue();
        Directory.Exists(unused).ShouldBeFalse();
    }

    // Makes a .vsext file that contains the files
    string CreatePackage(params (string Path, string Contents)[] files)
    {
        var packagePath = Path.Combine(_packages.Path, $"{Guid.NewGuid():N}{ExtensionPackageCache.PackageExtension}");
        using var archive = ZipFile.Open(packagePath, ZipArchiveMode.Create);
        foreach (var file in files)
        {
            using var writer = new StreamWriter(archive.CreateEntry(file.Path).Open());
            writer.Write(file.Contents);
        }

        return packagePath;
    }
}

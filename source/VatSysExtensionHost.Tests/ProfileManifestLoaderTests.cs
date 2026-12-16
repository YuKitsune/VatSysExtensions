using System.IO;
using Shouldly;

namespace VatSysExtensionHost.Tests;

public sealed class ProfileManifestLoaderTests : IDisposable
{
    // Nothing listens on this port, thus the download fails at once
    const string UnavailableSource = "https://127.0.0.1:1/extensions.json";

    readonly TemporaryDirectory _profile = new();
    readonly TemporaryDirectory _cache = new();

    public void Dispose()
    {
        _profile.Dispose();
        _cache.Dispose();
    }

    [Fact]
    public async Task LoadAsync_ProfileHasNoManifest_ReturnsNoManifest()
    {
        var loader = new ProfileManifestLoader(_cache.Path);

        var result = await loader.LoadAsync(_profile.Path);

        result.Manifest.ShouldBeNull();
        result.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public async Task LoadAsync_LocalManifest_ReturnsTheManifest()
    {
        _profile.WriteFile(ProfileManifest.FileName, """
            {
              "schemaVersion": "1.0.0",
              "extensions": { "a": { "policy": "required" } }
            }
            """);
        var loader = new ProfileManifestLoader(_cache.Path);

        var result = await loader.LoadAsync(_profile.Path);

        result.Manifest.ShouldNotBeNull().FindRule("a").ShouldNotBeNull().Policy.ShouldBe(ExtensionPolicy.Required);
        result.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public async Task LoadAsync_LocalManifestIsNotValid_Throws()
    {
        _profile.WriteFile(ProfileManifest.FileName, "not json");
        var loader = new ProfileManifestLoader(_cache.Path);

        await Should.ThrowAsync<InvalidDataException>(() => loader.LoadAsync(_profile.Path));
    }

    [Fact]
    public async Task LoadAsync_RemoteManifestIsNotAvailable_ReturnsTheCopyWithAWarning()
    {
        _profile.WriteFile(ProfileManifest.FileName, $$"""
            { "schemaVersion": "1.0.0", "source": "{{UnavailableSource}}" }
            """);
        _cache.WriteFile($"{Hashing.Sha256(new Uri(UnavailableSource).AbsoluteUri)}.json", """
            {
              "schemaVersion": "1.0.0",
              "extensions": { "a": { "policy": "disallowed" } }
            }
            """);
        var loader = new ProfileManifestLoader(_cache.Path);

        var result = await loader.LoadAsync(_profile.Path);

        result.Manifest.ShouldNotBeNull().FindRule("a").ShouldNotBeNull().Policy.ShouldBe(ExtensionPolicy.Disallowed);
        result.Warnings.ShouldHaveSingleItem().ShouldContain("The extension host uses the copy");
    }

    [Fact]
    public async Task LoadAsync_RemoteManifestIsNotAvailableAndThereIsNoCopy_Throws()
    {
        _profile.WriteFile(ProfileManifest.FileName, $$"""
            { "schemaVersion": "1.0.0", "source": "{{UnavailableSource}}" }
            """);
        var loader = new ProfileManifestLoader(_cache.Path);

        var exception = await Should.ThrowAsync<InvalidOperationException>(() => loader.LoadAsync(_profile.Path));

        exception.Message.ShouldContain($"Cannot use the extension manifest from {UnavailableSource}");
    }
}

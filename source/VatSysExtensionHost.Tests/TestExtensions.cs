using System.IO;
using System.Text.Json;
using NuGet.Versioning;

namespace VatSysExtensionHost.Tests;

/// <summary>
/// Makes the extensions and the manifests for the tests.
/// </summary>
static class TestExtensions
{
    /// <summary>
    /// Makes an extension from a manifest that is not in a file. The name of the extension is its ID.
    /// </summary>
    /// <param name="id">The ID of the extension.</param>
    /// <param name="version">The version of the extension.</param>
    /// <param name="dependencies">The ID and the version range of each dependency.</param>
    public static LoadedExtension Create(string id, string version, params (string Id, string Range)[] dependencies)
    {
        var directory = Path.Combine(Path.GetTempPath(), "VatSysExtensionHost.Tests", id, version);
        var manifest = new ExtensionManifest(
            Path.Combine(directory, ExtensionManifest.FileName),
            id,
            id,
            NuGetVersion.Parse(version),
            Developer: null,
            Description: null,
            License: null,
            new Dictionary<string, string>(),
            Icon: null,
            Path.Combine(directory, $"{id}.dll"),
            dependencies.ToDictionary(d => d.Id, d => VersionRange.Parse(d.Range)));

        return new LoadedExtension(manifest, manifest.ManifestPath);
    }

    /// <summary>
    /// Makes the text of a valid <c>extension.json</c> file. The name of the extension is its ID.
    /// </summary>
    /// <param name="id">The ID of the extension.</param>
    /// <param name="version">The version of the extension.</param>
    /// <param name="dependencies">The ID and the version range of each dependency.</param>
    public static string ManifestJson(string id, string version = "1.0.0", params (string Id, string Range)[] dependencies)
    {
        return JsonSerializer.Serialize(new
        {
            schemaVersion = "1.0.0",
            id,
            name = id,
            version,
            entryAssembly = $"{id}.dll",
            dependencies = dependencies.ToDictionary(d => d.Id, d => d.Range)
        });
    }

    /// <summary>
    /// Reads a profile manifest from its JSON text.
    /// </summary>
    public static ProfileManifest Profile(string json) => ProfileManifest.Parse(json, "test");
}

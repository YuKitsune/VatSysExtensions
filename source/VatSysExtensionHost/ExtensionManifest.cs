using System.IO;
using System.Text.Json;
using NuGet.Versioning;

namespace VatSysExtensionHost;

/// <summary>
/// The contents of the <c>extension.json</c> file of an extension.
/// </summary>
/// <param name="ManifestPath">The full path of the <c>extension.json</c> file.</param>
/// <param name="Id">Identifies the extension. Only one extension with the same ID can run at a time.</param>
/// <param name="Name">The name that the Extension Manager shows.</param>
/// <param name="Version">The version of the extension. It follows SemVer 2.0.</param>
/// <param name="Developer">The person or the organisation that makes the extension, or <c>null</c>.</param>
/// <param name="Description">What the extension does, or <c>null</c>.</param>
/// <param name="License">The license of the extension (for example, an SPDX expression), or <c>null</c>.</param>
/// <param name="Links">Links about the extension. The key is the type of the link (for example, <c>homepage</c>).</param>
/// <param name="Icon">The path of the icon, relative to the manifest, or <c>null</c>.</param>
/// <param name="EntryAssemblyPath">The full path of the assembly that contains the extension class.</param>
/// <param name="Dependencies">
/// The other extensions that this extension needs. The key is the ID, and the value is the range of versions that this
/// extension can use.
/// </param>
sealed record ExtensionManifest(
    string ManifestPath,
    string Id,
    string Name,
    NuGetVersion Version,
    string? Developer,
    string? Description,
    string? License,
    IReadOnlyDictionary<string, string> Links,
    string? Icon,
    string EntryAssemblyPath,
    IReadOnlyDictionary<string, VersionRange> Dependencies)
{
    public const string FileName = "extension.json";

    // The version of the manifest format that this extension host can read
    const int SupportedSchemaVersion = 1;

    static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>
    /// The directory that contains the <c>extension.json</c> file.
    /// </summary>
    public string Directory => Path.GetDirectoryName(ManifestPath);

    /// <summary>
    /// Reads and checks an <c>extension.json</c> file.
    /// </summary>
    /// <param name="manifestPath">The path of the <c>extension.json</c> file.</param>
    /// <exception cref="InvalidDataException">The file is not a valid manifest.</exception>
    public static ExtensionManifest Read(string manifestPath)
    {
        manifestPath = Path.GetFullPath(manifestPath);

        ManifestFile file;
        try
        {
            file = JsonSerializer.Deserialize<ManifestFile>(File.ReadAllText(manifestPath), SerializerOptions)
                ?? throw Invalid(manifestPath, "The file is empty");
        }
        catch (JsonException ex)
        {
            throw Invalid(manifestPath, $"The file is not valid JSON: {ex.Message}");
        }

        if (file.SchemaVersion != SupportedSchemaVersion)
        {
            throw Invalid(
                manifestPath,
                $"The schema version is {file.SchemaVersion?.ToString() ?? "missing"}. This extension host reads only version {SupportedSchemaVersion}.");
        }

        var id = Required(manifestPath, file.Id, "id");
        var name = Required(manifestPath, file.Name, "name");
        var versionText = Required(manifestPath, file.Version, "version");
        var entryAssembly = Required(manifestPath, file.EntryAssembly, "entryAssembly");

        if (!NuGetVersion.TryParseStrict(versionText, out var version))
            throw Invalid(manifestPath, $"The version {versionText} is not a valid SemVer 2.0 version");

        return new ExtensionManifest(
            manifestPath,
            id,
            name,
            version,
            file.Developer,
            file.Description,
            file.License,
            file.Links ?? new Dictionary<string, string>(),
            file.Icon,
            GetPathInDirectory(manifestPath, entryAssembly, "entryAssembly"),
            ReadDependencies(manifestPath, id, file.Dependencies));
    }

    static Dictionary<string, VersionRange> ReadDependencies(
        string manifestPath,
        string id,
        Dictionary<string, string>? dependencies)
    {
        var result = new Dictionary<string, VersionRange>();
        foreach (var dependency in dependencies ?? new Dictionary<string, string>())
        {
            if (dependency.Key == id)
                throw Invalid(manifestPath, "The extension cannot depend on itself");

            if (!VersionRange.TryParse(dependency.Value, out var range))
                throw Invalid(manifestPath, $"The version range {dependency.Value} of {dependency.Key} is not a valid NuGet version range");

            if (!range.CanMatchAnyVersion())
                throw Invalid(manifestPath, $"The version range {dependency.Value} of {dependency.Key} cannot match a version");

            result.Add(dependency.Key, range);
        }

        return result;
    }

    static string Required(string manifestPath, string? value, string propertyName)
    {
        return string.IsNullOrWhiteSpace(value)
            ? throw Invalid(manifestPath, $"The property {propertyName} is missing")
            : value!;
    }

    // The path must be in the directory of the manifest, so that a manifest cannot load files from other places
    static string GetPathInDirectory(string manifestPath, string relativePath, string propertyName)
    {
        var directory = Path.GetDirectoryName(manifestPath) + Path.DirectorySeparatorChar;
        var fullPath = Path.GetFullPath(Path.Combine(directory, relativePath));
        if (!fullPath.StartsWith(directory, StringComparison.OrdinalIgnoreCase))
            throw Invalid(manifestPath, $"The path in {propertyName} must be in the directory of the manifest");

        return fullPath;
    }

    static InvalidDataException Invalid(string manifestPath, string problem) =>
        new($"{manifestPath} is not a valid extension manifest. {problem}.");

    // The file as it is in JSON. Read checks the values.
    sealed class ManifestFile
    {
        public int? SchemaVersion { get; set; }
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? Version { get; set; }
        public string? Developer { get; set; }
        public string? Description { get; set; }
        public string? License { get; set; }
        public Dictionary<string, string>? Links { get; set; }
        public string? Icon { get; set; }
        public string? EntryAssembly { get; set; }
        public Dictionary<string, string>? Dependencies { get; set; }
    }
}

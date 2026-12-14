using System.IO;
using System.Text.Json;
using NuGet.Versioning;

namespace VatSysExtensionHost;

enum ExtensionPolicy
{
    /// <summary>
    /// The profile allows the extension, but does not need it.
    /// </summary>
    Optional,

    /// <summary>
    /// The profile needs the extension. If no allowed version is installed, the extension host shows an error.
    /// </summary>
    Required,

    /// <summary>
    /// The profile does not allow the extension (for example, because it conflicts with another extension).
    /// </summary>
    Disallowed
}

/// <param name="Id">The ID of the extension.</param>
/// <param name="Policy">If the profile needs, allows, or does not allow the extension.</param>
/// <param name="Version">The versions that the profile allows, or <c>null</c> to allow all versions.</param>
/// <param name="Reason">Why the profile does not allow the extension, or <c>null</c>.</param>
sealed record ProfileExtensionRule(string Id, ExtensionPolicy Policy, VersionRange? Version, string? Reason);

/// <summary>
/// The contents of the <c>extensions.json</c> file in the root of a vatSys profile. It tells the extension host which
/// extensions the profile needs, allows, and does not allow.
/// </summary>
/// <param name="AllowUnlisted">If <c>false</c>, the profile allows only the extensions that it lists.</param>
/// <param name="Rules">The rules for the listed extensions. The key is the ID of the extension.</param>
sealed record ProfileManifest(bool AllowUnlisted, IReadOnlyDictionary<string, ProfileExtensionRule> Rules)
{
    public const string FileName = "extensions.json";

    // The version of the manifest format that this extension host can read
    const int SupportedSchemaVersion = 1;

    static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public ProfileExtensionRule? FindRule(string id) => Rules.TryGetValue(id, out var rule) ? rule : null;

    /// <summary>
    /// Gets the <c>source</c> property: the URL of the remote manifest that replaces this manifest.
    /// </summary>
    /// <param name="json">The text of the manifest.</param>
    /// <param name="sourceName">The path or the URL of the manifest, for the error messages.</param>
    /// <returns>The URL, or <c>null</c> if the manifest has no source.</returns>
    /// <exception cref="InvalidDataException">The manifest is not valid.</exception>
    public static Uri? ReadSource(string json, string sourceName)
    {
        var file = Deserialize(json, sourceName);
        if (string.IsNullOrWhiteSpace(file.Source))
            return null;

        if (!Uri.TryCreate(file.Source, UriKind.Absolute, out var source) || source.Scheme != Uri.UriSchemeHttps)
            throw Invalid(sourceName, $"The source {file.Source} is not an HTTPS URL");

        return source;
    }

    /// <summary>
    /// Reads and checks a manifest.
    /// </summary>
    /// <param name="json">The text of the manifest.</param>
    /// <param name="sourceName">The path or the URL of the manifest, for the error messages.</param>
    /// <exception cref="InvalidDataException">The manifest is not valid.</exception>
    public static ProfileManifest Parse(string json, string sourceName)
    {
        var file = Deserialize(json, sourceName);

        var rules = new Dictionary<string, ProfileExtensionRule>();
        foreach (var extension in file.Extensions ?? new Dictionary<string, RuleFile>())
        {
            var id = extension.Key;
            var policy = ReadPolicy(sourceName, id, extension.Value.Policy);

            VersionRange? version = null;
            if (!string.IsNullOrWhiteSpace(extension.Value.Version))
            {
                if (!VersionRange.TryParse(extension.Value.Version, out version))
                    throw Invalid(sourceName, $"The version range {extension.Value.Version} of {id} is not a valid NuGet version range");

                if (!version.CanMatchAnyVersion())
                    throw Invalid(sourceName, $"The version range {extension.Value.Version} of {id} cannot match a version");
            }

            rules.Add(id, new ProfileExtensionRule(id, policy, version, extension.Value.Reason));
        }

        return new ProfileManifest(file.AllowUnlisted ?? true, rules);
    }

    static ManifestFile Deserialize(string json, string sourceName)
    {
        ManifestFile file;
        try
        {
            file = JsonSerializer.Deserialize<ManifestFile>(json, SerializerOptions)
                ?? throw Invalid(sourceName, "The file is empty");
        }
        catch (JsonException ex)
        {
            throw Invalid(sourceName, $"The file is not valid JSON: {ex.Message}");
        }

        if (file.SchemaVersion != SupportedSchemaVersion)
        {
            throw Invalid(
                sourceName,
                $"The schema version is {file.SchemaVersion?.ToString() ?? "missing"}. This extension host reads only version {SupportedSchemaVersion}.");
        }

        return file;
    }

    static ExtensionPolicy ReadPolicy(string sourceName, string id, string? policy)
    {
        if (string.IsNullOrWhiteSpace(policy))
            return ExtensionPolicy.Optional;

        return Enum.TryParse<ExtensionPolicy>(policy, ignoreCase: true, out var result) && Enum.IsDefined(typeof(ExtensionPolicy), result)
            ? result
            : throw Invalid(sourceName, $"The policy {policy} of {id} is not required, optional, or disallowed");
    }

    static InvalidDataException Invalid(string sourceName, string problem) =>
        new($"{sourceName} is not a valid profile extension manifest. {problem}.");

    // The file as it is in JSON. Parse checks the values.
    sealed class ManifestFile
    {
        public int? SchemaVersion { get; set; }
        public string? Source { get; set; }
        public bool? AllowUnlisted { get; set; }
        public Dictionary<string, RuleFile>? Extensions { get; set; }
    }

    sealed class RuleFile
    {
        public string? Policy { get; set; }
        public string? Version { get; set; }
        public string? Reason { get; set; }
    }
}

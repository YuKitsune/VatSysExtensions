using NuGet.Versioning;

namespace VatSysExtensionHost;

/// <summary>
/// Checks the <c>schemaVersion</c> of the manifests (<c>extension.json</c> and <c>extensions.json</c>). The schema
/// version is a SemVer 2.0 version.
/// </summary>
static class ManifestSchema
{
    // The major version of the manifest formats that this extension host can read. A new minor or patch version only
    // adds properties, and this host ignores the properties that it does not know.
    const int SupportedMajorVersion = 1;

    /// <summary>
    /// Gets why this extension host cannot read a manifest with the schema version.
    /// </summary>
    /// <returns>The problem, or <c>null</c> if this extension host can read the manifest.</returns>
    public static string? FindProblem(string? schemaVersion)
    {
        if (string.IsNullOrWhiteSpace(schemaVersion))
            return "The schema version is missing";

        if (!NuGetVersion.TryParseStrict(schemaVersion, out var version))
            return $"The schema version {schemaVersion} is not a SemVer 2.0 version";

        return version.Major == SupportedMajorVersion
            ? null
            : $"The schema version is {schemaVersion}. This extension host reads only version {SupportedMajorVersion}.x.x";
    }
}

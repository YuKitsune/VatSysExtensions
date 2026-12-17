using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Runtime.Versioning;
using Fallout.Common.IO;
using Microsoft.Win32;
using Serilog;

namespace VatSysExtensions.Fallout;

/// <summary>
/// Build tasks for vatSys extensions: make the <c>.vsext</c> package, and install the extension to a vatSys plugins
/// directory.
/// </summary>
public static class ExtensionBuildTasks
{
    internal const string VatSysRegistryKey = @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Sawbe\vatSys";

    public const string ManifestFileName = "extension.json";
    public const string PackageExtension = ".vsext";

    /// <summary>
    /// Makes the <c>.vsext</c> package of an extension. The package contains all the files in the directory, with
    /// <c>extension.json</c> at its root. The <c>extension.json</c> in the package has <paramref name="version"/>. The
    /// <c>extension.json</c> in the directory does not change.
    /// </summary>
    /// <param name="extensionDirectory">The directory that contains <c>extension.json</c> and the extension files.</param>
    /// <param name="packageDirectory">The directory to put the package in.</param>
    /// <param name="extensionName">
    /// The name of the package file, without spaces. We recommend <c>{Name}Extension</c> (for example,
    /// <c>MaestroExtension</c>).
    /// </param>
    /// <param name="version">
    /// The version of the extension. It must be a SemVer 2.0 version (for example, <c>1.2.3</c> or <c>1.2.3-beta.1</c>).
    /// </param>
    /// <returns>The path of the package: <c>{extensionName}.{version}.vsext</c>.</returns>
    public static AbsolutePath Pack(
        AbsolutePath extensionDirectory,
        AbsolutePath packageDirectory,
        string extensionName,
        string version)
    {
        if (string.IsNullOrWhiteSpace(extensionName))
            throw new ArgumentException("The extension name cannot be empty", nameof(extensionName));

        if (string.IsNullOrWhiteSpace(version))
            throw new ArgumentException("The version cannot be empty", nameof(version));

        var manifestPath = extensionDirectory / ManifestFileName;
        if (!manifestPath.FileExists())
            throw new FileNotFoundException($"{extensionDirectory} has no {ManifestFileName}");

        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath)) as JsonObject
            ?? throw new InvalidDataException($"{manifestPath} must contain a JSON object");

        manifest["version"] = version;

        var packagePath = packageDirectory / $"{extensionName}.{version}{PackageExtension}";
        packageDirectory.CreateDirectory();
        if (packagePath.FileExists())
            packagePath.DeleteFile();

        Log.Information("Packaging {ExtensionDirectory} to {PackagePath}", extensionDirectory, packagePath);
        ZipFile.CreateFromDirectory(extensionDirectory, packagePath, CompressionLevel.Optimal, includeBaseDirectory: false);

        // Put the manifest with the version in the place of the manifest from the directory
        using (var archive = ZipFile.Open(packagePath, ZipArchiveMode.Update))
        {
            archive.GetEntry(ManifestFileName)?.Delete();
            using var writer = new StreamWriter(
                archive.CreateEntry(ManifestFileName, CompressionLevel.Optimal).Open(),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            // The relaxed encoder writes '+' (in the build metadata of a version) as it is, and not as +
            writer.Write(manifest.ToJsonString(new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }));
        }

        return packagePath;
    }

    /// <summary>
    /// Copies the extension to <c>{pluginsDirectory}\{directoryName}</c>. The extension host loads it when vatSys
    /// starts. See <see cref="GetPluginsDirectory"/> for the plugins directory.
    /// </summary>
    /// <param name="extensionDirectory">
    /// The directory that contains <c>extension.json</c> and the extension files.
    /// </param>
    /// <param name="directoryName">The name of the directory of the extension in the plugins directory.</param>
    /// <param name="profileName">
    /// The name of the vatSys profile, or <c>null</c> to install the extension for all the profiles.
    /// </param>
    /// <returns>The directory that the extension was installed to.</returns>
    /// <exception cref="UnauthorizedAccessException">
    /// Windows does not allow the change. Usually, the vatSys directory is in Program Files, and the build must run as
    /// an administrator.
    /// </exception>
    [SupportedOSPlatform("windows")]
    public static AbsolutePath Install(
        AbsolutePath extensionDirectory,
        string directoryName,
        string? profileName = null)
    {
        ReadIdAndVersion(extensionDirectory);

        var installDirectory = GetPluginsDirectory(profileName) / directoryName;
        RunWithFileAccess(installDirectory, () =>
        {
            installDirectory.CreateOrCleanDirectory();
            foreach (var file in extensionDirectory.GetFiles())
                file.CopyToDirectory(installDirectory, ExistsPolicy.MergeAndOverwrite);
        });

        Log.Information("Extension installed to {InstallDirectory}", installDirectory);
        return installDirectory;
    }

    /// <summary>
    /// Deletes <c>{pluginsDirectory}\{directoryName}</c>. See <see cref="GetPluginsDirectory"/> for the plugins
    /// directory.
    /// </summary>
    /// <param name="directoryName">The name of the directory of the extension in the plugins directory.</param>
    /// <param name="profileName">
    /// The name of the vatSys profile, or <c>null</c> to uninstall the extension for all the profiles.
    /// </param>
    /// <exception cref="UnauthorizedAccessException">
    /// Windows does not allow the change. Usually, the vatSys directory is in Program Files, and the build must run as
    /// an administrator.
    /// </exception>
    [SupportedOSPlatform("windows")]
    public static void Uninstall(string directoryName, string? profileName = null)
    {
        var installDirectory = GetPluginsDirectory(profileName) / directoryName;
        RunWithFileAccess(installDirectory, () => installDirectory.DeleteDirectory());
        Log.Information("Extension uninstalled from {InstallDirectory}", installDirectory);
    }

    /// <summary>
    /// Gets the vatSys plugins directory that the extension host loads the extensions from.
    /// </summary>
    /// <param name="profileName">
    /// The name of the vatSys profile, or <c>null</c> for the plugins directory of all the profiles.
    /// </param>
    /// <returns>
    /// <c>Documents\vatSys Files\Profiles\{profileName}\Plugins</c>, or
    /// <c>&lt;vatSys directory&gt;\bin\Plugins</c> if <paramref name="profileName"/> is <c>null</c>.
    /// </returns>
    [SupportedOSPlatform("windows")]
    public static AbsolutePath GetPluginsDirectory(string? profileName) =>
        string.IsNullOrEmpty(profileName)
            ? GetVatSysDirectory() / "bin" / "Plugins"
            : GetProfileDirectory(profileName) / "Plugins";

    /// <summary>
    /// <c>Documents\vatSys Files\Profiles\{profileName}</c>.
    /// </summary>
    public static AbsolutePath GetProfileDirectory(string profileName)
    {
        var documentsPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return (AbsolutePath)Path.Combine(documentsPath, "vatSys Files", "Profiles", profileName);
    }

    /// <summary>
    /// Gets the directory that vatSys is installed in. The vatSys installer writes it to the registry.
    /// </summary>
    /// <exception cref="InvalidOperationException">vatSys is not installed.</exception>
    [SupportedOSPlatform("windows")]
    public static AbsolutePath GetVatSysDirectory()
    {
        var path = Registry.GetValue(VatSysRegistryKey, "Path", null) as string;
        return string.IsNullOrEmpty(path)
            ? throw new InvalidOperationException(
                $"Cannot find vatSys. The registry key {VatSysRegistryKey} has no Path value.")
            : (AbsolutePath)path;
    }

    // Usually, the vatSys directory is in Program Files. Only an administrator can change the files in it.
    static void RunWithFileAccess(AbsolutePath directory, Action action)
    {
        try
        {
            action();
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new UnauthorizedAccessException(
                $"Cannot change {directory}: {ex.Message} Run the build again as an administrator, or install the " +
                "extension to a profile.",
                ex);
        }
    }

    // Checks that the directory has a manifest with an ID and a version, so that a broken build is not installed
    static (string Id, string Version) ReadIdAndVersion(AbsolutePath extensionDirectory)
    {
        var manifestPath = extensionDirectory / ManifestFileName;
        if (!manifestPath.FileExists())
            throw new FileNotFoundException($"{extensionDirectory} has no {ManifestFileName}");

        using var document = JsonDocument.Parse(File.ReadAllText(manifestPath));
        var id = GetString(document.RootElement, "id");
        var version = GetString(document.RootElement, "version");
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(version))
            throw new InvalidDataException($"{manifestPath} must have an id and a version");

        if (version.Contains('$'))
            throw new InvalidDataException($"{manifestPath} has the version {version}. Write the version of the extension in the manifest.");

        return (id, version);
    }

    static string? GetString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}

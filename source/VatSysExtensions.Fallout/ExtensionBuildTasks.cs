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
    // TODO: Take the path of the package as a parameter, in place of the package directory and the extension name. Then the
    //  build has the only copy of the package name, and it can give the same path to Install (breaking change).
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
    /// Copies the extension package to <c>{pluginsDirectory}\{fileName}.vsext</c>. If the file exists, it will be replaced.
    /// The extension host loads the package when vatSys starts. The extension can be reloaded from the Extension Manager.
    /// See <see cref="GetPluginsDirectory"/> for the plugins directory.
    /// </summary>
    /// <param name="packagePath">The <c>.vsext</c> file of the extension.</param>
    /// <param name="fileName">
    /// The name of the package file in the plugins directory, without <c>.vsext</c>. Use the same name for each build,
    /// so that Reload loads the new build.
    /// </param>
    /// <param name="profileName">
    /// The name of the vatSys profile, or <c>null</c> to install the extension for all the profiles.
    /// </param>
    /// <returns>The path of the package in the plugins directory.</returns>
    /// <exception cref="UnauthorizedAccessException">
    /// Windows does not allow the change. Usually, the vatSys directory is in Program Files, and the build must run as
    /// an administrator.
    /// </exception>
    [SupportedOSPlatform("windows")]
    public static AbsolutePath Install(AbsolutePath packagePath, string fileName, string? profileName = null)
    {
        if (!packagePath.FileExists())
            throw new FileNotFoundException($"Cannot find the package {packagePath}");

        var installPath = GetPluginsDirectory(profileName) / $"{fileName}{PackageExtension}";
        RunWithFileAccess(installPath, () => packagePath.Copy(installPath, ExistsPolicy.FileOverwrite));

        Log.Information("Extension installed to {InstallPath}", installPath);
        return installPath;
    }

    /// <summary>
    /// Deletes <c>{pluginsDirectory}\{fileName}.vsext</c>. See <see cref="GetPluginsDirectory"/> for the plugins
    /// directory.
    /// </summary>
    /// <param name="fileName">The name of the package file in the plugins directory, without <c>.vsext</c>.</param>
    /// <param name="profileName">
    /// The name of the vatSys profile, or <c>null</c> to uninstall the extension for all the profiles.
    /// </param>
    /// <exception cref="UnauthorizedAccessException">
    /// Windows does not allow the change. Usually, the vatSys directory is in Program Files, and the build must run as
    /// an administrator.
    /// </exception>
    [SupportedOSPlatform("windows")]
    public static void Uninstall(string fileName, string? profileName = null)
    {
        var installPath = GetPluginsDirectory(profileName) / $"{fileName}{PackageExtension}";
        RunWithFileAccess(installPath, () => installPath.DeleteFile());
        Log.Information("Extension uninstalled from {InstallPath}", installPath);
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
    static void RunWithFileAccess(AbsolutePath path, Action action)
    {
        try
        {
            action();
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new UnauthorizedAccessException(
                $"Cannot change {path}: {ex.Message} Run the build again as an administrator, or install the " +
                "extension to a profile.",
                ex);
        }
    }
}

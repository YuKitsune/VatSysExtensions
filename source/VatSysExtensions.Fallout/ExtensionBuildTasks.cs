using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fallout.Common.IO;
using Fallout.Common.Tools.ILRepack;
using Serilog;

namespace VatSysExtensions.Fallout;

/// <summary>
/// Build tasks for vatSys extensions: merge the dependencies, make the <c>.vsext</c> package, and install the extension
/// to a vatSys profile.
/// </summary>
public static class ExtensionBuildTasks
{
    public const string ManifestFileName = "extension.json";
    public const string PackageExtension = ".vsext";

    // Harmony stays a separate file, because the copies of Harmony share their state through it
    static readonly string[] DefaultSeparateAssemblies = ["0Harmony.dll"];

    /// <summary>
    /// Merges the dependencies in the output directory into the main assembly with ILRepack, and deletes the merged files.
    /// </summary>
    /// <remarks>
    /// The build project must download the ILRepack tool. Add <c>&lt;PackageDownload Include="ILRepack" Version="[2.0.44]" /&gt;</c>
    /// to the build project.
    /// </remarks>
    /// <param name="outputDirectory">The build output directory of the extension or the plugin.</param>
    /// <param name="mainAssemblyName">The file name of the main assembly (for example, <c>MyExtension.dll</c>).</param>
    /// <param name="separateAssemblies">The file names of the assemblies that stay separate. The default is Harmony.</param>
    public static void Repack(AbsolutePath outputDirectory, string mainAssemblyName, IEnumerable<string>? separateAssemblies = null)
    {
        var mainAssembly = outputDirectory / mainAssemblyName;
        if (!mainAssembly.FileExists())
            throw new FileNotFoundException($"Cannot find the main assembly {mainAssembly}");

        var separate = new HashSet<string>(separateAssemblies ?? DefaultSeparateAssemblies, StringComparer.OrdinalIgnoreCase);
        var assembliesToMerge = outputDirectory
            .GlobFiles("*.dll")
            .Where(a => a != mainAssembly && !separate.Contains(a.Name))
            .ToArray();

        if (assembliesToMerge.Length == 0)
        {
            Log.Information("No assemblies to merge into {MainAssembly}", mainAssembly);
            return;
        }

        Log.Information("Merging {Count} assemblies into {MainAssembly}", assembliesToMerge.Length, mainAssembly);
        foreach (var assembly in assembliesToMerge)
            Log.Information("  - {Assembly}", assembly.Name);

        // Do not internalize: the extension host finds the VatSysExtensions types by their public full names
        ILRepackTasks.ILRepack(new ILRepackSettings()
            .SetAssemblies([mainAssembly.ToString(), ..assembliesToMerge.Select(a => a.ToString())])
            .SetInternalize(false)
            .SetParallel(true)
            .SetOutput(mainAssembly.ToString())
            .SetLib(outputDirectory.ToString()));

        foreach (var assembly in assembliesToMerge)
            assembly.DeleteFile();
    }

    /// <summary>
    /// Makes the <c>.vsext</c> package of an extension. The package contains all the files in the directory, with
    /// <c>extension.json</c> at its root. The <c>extension.json</c> in the package has <paramref name="version"/>. The
    /// <c>extension.json</c> in the directory does not change.
    /// </summary>
    /// <param name="extensionDirectory">The directory that contains <c>extension.json</c> and the extension files.</param>
    /// <param name="packageDirectory">The directory to put the package in.</param>
    /// <param name="version">
    /// The version of the extension. It must be a SemVer 2.0 version (for example, <c>1.2.3</c> or <c>1.2.3-beta.1</c>).
    /// </param>
    /// <returns>The path of the package: <c>{id}-{version}.vsext</c>.</returns>
    public static AbsolutePath Pack(AbsolutePath extensionDirectory, AbsolutePath packageDirectory, string version)
    {
        if (string.IsNullOrWhiteSpace(version))
            throw new ArgumentException("The version cannot be empty", nameof(version));

        var manifestPath = extensionDirectory / ManifestFileName;
        if (!manifestPath.FileExists())
            throw new FileNotFoundException($"{extensionDirectory} has no {ManifestFileName}");

        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath)) as JsonObject
            ?? throw new InvalidDataException($"{manifestPath} must contain a JSON object");
        var id = manifest["id"]?.GetValueKind() == JsonValueKind.String ? manifest["id"]!.GetValue<string>() : null;
        if (string.IsNullOrWhiteSpace(id))
            throw new InvalidDataException($"{manifestPath} must have an id");

        manifest["version"] = version;

        var packagePath = packageDirectory / $"{id}-{version}{PackageExtension}";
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
    /// Copies the extension to <c>&lt;profile&gt;\Extensions\{directoryName}</c>. The extension host loads it when
    /// vatSys starts with the profile.
    /// </summary>
    /// <param name="extensionDirectory">The directory that contains <c>extension.json</c> and the extension files.</param>
    /// <param name="profileName">The name of the vatSys profile.</param>
    /// <param name="directoryName">The name of the directory of the extension in the profile.</param>
    /// <returns>The directory that the extension was installed to.</returns>
    public static AbsolutePath Install(AbsolutePath extensionDirectory, string profileName, string directoryName)
    {
        ReadIdAndVersion(extensionDirectory);

        var installDirectory = GetProfileExtensionsDirectory(profileName) / directoryName;
        installDirectory.CreateOrCleanDirectory();
        foreach (var file in extensionDirectory.GetFiles())
            file.CopyToDirectory(installDirectory, ExistsPolicy.MergeAndOverwrite);

        Log.Information("Extension installed to {InstallDirectory}", installDirectory);
        return installDirectory;
    }

    /// <summary>
    /// Deletes <c>&lt;profile&gt;\Extensions\{directoryName}</c>.
    /// </summary>
    public static void Uninstall(string profileName, string directoryName)
    {
        var installDirectory = GetProfileExtensionsDirectory(profileName) / directoryName;
        installDirectory.DeleteDirectory();
        Log.Information("Extension uninstalled from {InstallDirectory}", installDirectory);
    }

    /// <summary>
    /// <c>Documents\vatSys Files\Profiles\{profileName}</c>.
    /// </summary>
    public static AbsolutePath GetProfileDirectory(string profileName)
    {
        var documentsPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return (AbsolutePath)Path.Combine(documentsPath, "vatSys Files", "Profiles", profileName);
    }

    /// <summary>
    /// <c>Documents\vatSys Files\Profiles\{profileName}\Extensions</c>.
    /// </summary>
    public static AbsolutePath GetProfileExtensionsDirectory(string profileName) =>
        GetProfileDirectory(profileName) / "Extensions";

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

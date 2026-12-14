using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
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
    /// The analyzers and the source generators are not merged.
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
            .Where(a => !IsAnalyzer(a))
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

    // An analyzer or a source generator references Microsoft.CodeAnalysis. It runs in the compiler, and not in vatSys.
    // A project reference to an analyzer can put it in the output directory, but the directory does not contain
    // Microsoft.CodeAnalysis, thus ILRepack cannot merge it.
    static bool IsAnalyzer(AbsolutePath assemblyPath)
    {
        using var stream = File.OpenRead(assemblyPath);
        using var peReader = new PEReader(stream);
        if (!peReader.HasMetadata)
            return false;

        var metadata = peReader.GetMetadataReader();
        return metadata.AssemblyReferences
            .Select(handle => metadata.GetString(metadata.GetAssemblyReference(handle).Name))
            .Any(name => name.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal));
    }

    /// <summary>
    /// Makes the <c>.vsext</c> package of an extension. The package contains all the files in the directory, with
    /// <c>extension.json</c> at its root.
    /// </summary>
    /// <param name="extensionDirectory">The directory that contains <c>extension.json</c> and the extension files.</param>
    /// <param name="packageDirectory">The directory to put the package in.</param>
    /// <returns>The path of the package: <c>{id}-{version}.vsext</c>.</returns>
    public static AbsolutePath Pack(AbsolutePath extensionDirectory, AbsolutePath packageDirectory)
    {
        var (id, version) = ReadIdAndVersion(extensionDirectory);
        var packagePath = packageDirectory / $"{id}-{version}{PackageExtension}";

        packageDirectory.CreateDirectory();
        if (packagePath.FileExists())
            packagePath.DeleteFile();

        Log.Information("Packaging {ExtensionDirectory} to {PackagePath}", extensionDirectory, packagePath);
        ZipFile.CreateFromDirectory(extensionDirectory, packagePath, CompressionLevel.Optimal, includeBaseDirectory: false);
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

    // Checks that the directory has a manifest with an ID and a version, so that a broken build is not packaged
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
            throw new InvalidDataException($"{manifestPath} has the version {version}. The build did not replace the $version$ token.");

        return (id, version);
    }

    static string? GetString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}

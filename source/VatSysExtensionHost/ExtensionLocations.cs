using System.IO;
using vatsys;

namespace VatSysExtensionHost;

/// <summary>
/// The directories that contain the installed extensions.
/// </summary>
static class ExtensionLocations
{
    const string DirectoryName = "Extensions";

    /// <summary>
    /// <c>&lt;vatSys directory&gt;\Extensions</c>. The extensions in it are for all the profiles.
    /// </summary>
    public static string GlobalDirectory
    {
        get
        {
            // vatSys.exe is in <vatSys directory>\bin
            var binDirectory = Path.GetDirectoryName(typeof(MMI).Assembly.Location);
            return Path.GetFullPath(Path.Combine(binDirectory, "..", DirectoryName));
        }
    }

    /// <summary>
    /// <c>&lt;profile&gt;\Extensions</c>. The extensions in it are only for that profile.
    /// </summary>
    /// <param name="profileDirectory">The directory of the vatSys profile.</param>
    public static string GetProfileDirectory(string profileDirectory) => Path.Combine(profileDirectory, DirectoryName);

    /// <summary>
    /// The path of the cache of a type of file (for example, the extracted packages).
    /// </summary>
    public static string GetCacheDirectory(string name) =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VatSysExtensions",
            name);

    /// <summary>
    /// Finds the extensions in a directory: each <c>.vsext</c> file, and each subdirectory that has an
    /// <c>extension.json</c> file.
    /// </summary>
    /// <returns>The paths of the <c>.vsext</c> files and the <c>extension.json</c> files.</returns>
    public static IEnumerable<string> FindExtensions(string directory)
    {
        if (!Directory.Exists(directory))
            return [];

        var packages = Directory.GetFiles(directory, $"*{ExtensionPackageCache.PackageExtension}");
        var manifests = Directory.GetDirectories(directory)
            .Select(d => Path.Combine(d, ExtensionManifest.FileName))
            .Where(File.Exists);

        return packages.Concat(manifests);
    }
}

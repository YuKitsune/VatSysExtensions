using System.IO;
using vatsys;

namespace VatSysExtensionHost;

/// <summary>
/// The directories that contain the installed extensions.
/// </summary>
static class ExtensionLocations
{
    // The vatSys plugin directories. vatSys reads only the .dll files in them, thus it ignores the .vsext files. It loads the
    // .dll files of an extension directory, and locks them.
    const string PluginsDirectoryName = "Plugins";

    /// <summary>
    /// Gets the directories that can contain extensions, in the sequence that the extension host searches them:
    /// <list type="number">
    /// <item><c>&lt;profile&gt;\Plugins</c>. The extensions in it are only for that profile.</item>
    /// <item><c>&lt;vatSys directory&gt;\bin\Plugins</c>. The extensions in it are for all the profiles.</item>
    /// </list>
    /// </summary>
    /// <param name="profileDirectory">The directory of the vatSys profile, or <c>null</c> if no profile is loaded.</param>
    public static IReadOnlyList<string> GetSearchDirectories(string? profileDirectory)
    {
        // vatSys.exe is in <vatSys directory>\bin
        var binDirectory = Path.GetDirectoryName(typeof(MMI).Assembly.Location);

        var directories = new List<string>();
        if (profileDirectory is not null)
            directories.Add(Path.Combine(profileDirectory, PluginsDirectoryName));

        directories.Add(Path.Combine(binDirectory, PluginsDirectoryName));
        return directories;
    }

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

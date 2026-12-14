using System.IO;
using System.IO.Compression;

namespace VatSysExtensionHost;

/// <summary>
/// Extracts the extension packages (<c>.vsext</c> files) to a cache directory.
/// </summary>
/// <remarks>
/// <para>
/// Each package goes into a directory that has the SHA-256 hash of the package as its name. Thus, a package that did not
/// change is not extracted again, and two builds with the same version do not use the same directory.
/// </para>
/// <para>
/// Windows marks the files that it downloads from the internet, and the files that Explorer extracts from a downloaded
/// zip file. The extension host extracts the files itself, thus the files do not get the mark, and the user does not
/// need to unblock them.
/// </para>
/// </remarks>
/// <param name="cacheDirectory">The directory that contains the extracted packages.</param>
sealed class ExtensionPackageCache(string cacheDirectory)
{
    public const string PackageExtension = ".vsext";

    // The cache removes a directory that no load used for this time
    static readonly TimeSpan UnusedLifetime = TimeSpan.FromDays(7);

    /// <summary>
    /// Extracts the package, if it is not in the cache.
    /// </summary>
    /// <param name="packagePath">The path of the <c>.vsext</c> file.</param>
    /// <returns>The path of the <c>extension.json</c> file in the cache.</returns>
    /// <exception cref="InvalidDataException">
    /// The package is not a valid zip file, has no <c>extension.json</c> at its root, or has a file outside the package.
    /// </exception>
    public string Extract(string packagePath)
    {
        var directory = Path.Combine(cacheDirectory, Hashing.Sha256(File.ReadAllBytes(packagePath)));
        if (!Directory.Exists(directory))
        {
            // Extract to a temporary directory first, so that the cache never has a directory with part of a package
            var temporaryDirectory = $"{directory}.tmp-{Guid.NewGuid():N}";
            try
            {
                ExtractFiles(packagePath, temporaryDirectory);
                Directory.Move(temporaryDirectory, directory);
            }
            catch (IOException) when (Directory.Exists(directory))
            {
                // Another vatSys extracted the same package at the same time
            }
            finally
            {
                if (Directory.Exists(temporaryDirectory))
                    Directory.Delete(temporaryDirectory, recursive: true);
            }
        }

        // Keep the directory in the cache. See RemoveUnused.
        Directory.SetLastWriteTimeUtc(directory, DateTime.UtcNow);

        var manifestPath = Path.Combine(directory, ExtensionManifest.FileName);
        if (!File.Exists(manifestPath))
            throw new InvalidDataException($"{packagePath} has no {ExtensionManifest.FileName} at the root of the package");

        return manifestPath;
    }

    /// <summary>
    /// Removes the directories that no load used for 7 days. The extension host loads the assemblies from bytes, thus
    /// it does not lock the files, and the cache can remove a directory while vatSys runs.
    /// </summary>
    public void RemoveUnused()
    {
        if (!Directory.Exists(cacheDirectory))
            return;

        foreach (var directory in Directory.GetDirectories(cacheDirectory))
        {
            if (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(directory) < UnusedLifetime)
                continue;

            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Try again at the next start
            }
        }
    }

    static void ExtractFiles(string packagePath, string destination)
    {
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;

        ZipArchive archive;
        try
        {
            archive = ZipFile.OpenRead(packagePath);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"{packagePath} is not a valid extension package: {ex.Message}", ex);
        }

        using (archive)
        {
            foreach (var entry in archive.Entries)
            {
                // Do not let an entry such as ..\..\file write outside the cache
                var path = Path.GetFullPath(Path.Combine(root, entry.FullName));
                if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"{packagePath} has the file {entry.FullName}, which is outside the package");

                // A directory entry has no name
                if (entry.Name.Length == 0)
                {
                    Directory.CreateDirectory(path);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(path));
                entry.ExtractToFile(path);
            }
        }
    }
}

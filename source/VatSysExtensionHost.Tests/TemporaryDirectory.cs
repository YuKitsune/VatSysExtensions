using System.IO;

namespace VatSysExtensionHost.Tests;

/// <summary>
/// A new empty directory for one test. Dispose removes it.
/// </summary>
sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory()
    {
        Directory.CreateDirectory(Path);
    }

    public string Path { get; } = System.IO.Path.Combine(
        System.IO.Path.GetTempPath(),
        "VatSysExtensionHost.Tests",
        Guid.NewGuid().ToString("N"));

    /// <summary>
    /// Writes the file, and makes its directory if necessary.
    /// </summary>
    /// <returns>The full path of the file.</returns>
    public string WriteFile(string relativePath, string contents)
    {
        var path = System.IO.Path.Combine(Path, relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
        File.WriteAllText(path, contents);
        return path;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // The system removes the temporary files later
        }
    }
}

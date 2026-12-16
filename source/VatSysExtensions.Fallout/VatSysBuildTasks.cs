using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.Versioning;
using Fallout.Common.IO;
using Serilog;

namespace VatSysExtensions.Fallout;

/// <summary>
/// Build tasks for vatSys.
/// </summary>
public static class VatSysBuildTasks
{
    const string SetupUrl = "https://vatsys.sawbe.com/downloads/vatSysSetup.zip";

    /// <summary>
    /// Finds the vatSys files that this task extracted before. If they are not there, the task downloads the vatSys
    /// installer, and extracts the vatSys files from it. It does not install vatSys. A build can then reference
    /// <c>vatSys.exe</c> on a computer that does not have vatSys (for example, a build server).
    /// </summary>
    /// <remarks>
    /// To get a new version of vatSys, delete <paramref name="setupDirectory"/>.
    /// </remarks>
    /// <param name="setupDirectory">
    /// The directory to extract vatSys to. If it does not contain <c>bin\vatSys.exe</c>, the task deletes the files in it,
    /// and then extracts vatSys.
    /// </param>
    /// <returns>The path of <c>vatSys.exe</c>: <c>{setupDirectory}\bin\vatSys.exe</c>.</returns>
    /// <exception cref="InvalidOperationException">
    /// msiexec cannot extract the installer, or the installer does not contain <c>vatSys.exe</c>.
    /// </exception>
    [SupportedOSPlatform("windows")]
    public static async Task<AbsolutePath> FindOrDownloadVatSys(AbsolutePath setupDirectory)
    {
        var vatSysExePath = setupDirectory / "bin" / "vatSys.exe";
        if (vatSysExePath.FileExists())
        {
            Log.Information("Using the vatSys.exe that was extracted before: {Path}", vatSysExePath);
            return vatSysExePath;
        }

        // Keep the downloaded files outside the setup directory, because the task deletes the files in it
        var downloadDirectory = (AbsolutePath)Path.Combine(Path.GetTempPath(), $"vatSysSetup-{Guid.NewGuid():N}");
        downloadDirectory.CreateDirectory();
        try
        {
            var zipPath = downloadDirectory / "vatSysSetup.zip";
            Log.Information("Downloading vatSys from {Url}", SetupUrl);
            using (var httpClient = new HttpClient())
            using (var response = await httpClient.GetAsync(SetupUrl))
            {
                response.EnsureSuccessStatusCode();
                await using var fileStream = File.Create(zipPath);
                await response.Content.CopyToAsync(fileStream);
            }

            Log.Information("Extracting {ZipPath}", zipPath);
            ZipFile.ExtractToDirectory(zipPath, downloadDirectory, overwriteFiles: true);
            var msiPath = downloadDirectory / "vatSysSetup.msi";

            // An administrative installation (/a) extracts the files of the installer, and does not install vatSys
            Log.Information("Extracting {MsiPath} to {SetupDirectory}", msiPath, setupDirectory);
            setupDirectory.CreateOrCleanDirectory();
            using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = "msiexec",
                    Arguments = $"/a \"{msiPath}\" /qn TARGETDIR=\"{setupDirectory}\"",
                    UseShellExecute = false,
                    RedirectStandardError = true
                })
                ?? throw new InvalidOperationException("Cannot start msiexec");

            await process.WaitForExitAsync();
            if (process.ExitCode != 0)
            {
                var error = await process.StandardError.ReadToEndAsync();
                throw new InvalidOperationException(
                    $"msiexec cannot extract {msiPath}. The exit code is {process.ExitCode}. {error}");
            }

            if (!vatSysExePath.FileExists())
                throw new InvalidOperationException($"The vatSys installer does not contain {vatSysExePath}");

            Log.Information("vatSys.exe extracted to {Path}", vatSysExePath);
            return vatSysExePath;
        }
        finally
        {
            downloadDirectory.DeleteDirectory();
        }
    }
}

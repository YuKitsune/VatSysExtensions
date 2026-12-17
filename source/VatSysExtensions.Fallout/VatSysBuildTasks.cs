using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.Versioning;
using Fallout.Common;
using Fallout.Common.IO;
using Microsoft.Win32;
using Serilog;

namespace VatSysExtensions.Fallout;

/// <summary>
/// Build tasks for vatSys.
/// </summary>
public static class VatSysBuildTasks
{
    const string SetupUrl = "https://vatsys.sawbe.com/downloads/vatSysSetup.zip";

    /// <summary>
    /// Finds <c>vatSys.exe</c>, so that a build can reference it. The task uses the first of these:
    /// <list type="number">
    /// <item>The vatSys that is installed. The vatSys installer writes its directory to the registry.</item>
    /// <item>The vatSys files that this task extracted before, in <c>vatsys-setup</c> in the temporary directory of the
    /// build (<c>.fallout\temp</c>).</item>
    /// <item>The vatSys installer. The task downloads it, and extracts the vatSys files from it to that directory. It does
    /// not install vatSys. So a computer that does not have vatSys can build (for example, a build server).</item>
    /// </list>
    /// </summary>
    /// <remarks>
    /// To download a new version of vatSys, delete <c>.fallout\temp\vatsys-setup</c>.
    /// </remarks>
    /// <returns>The path of <c>vatSys.exe</c>.</returns>
    /// <exception cref="InvalidOperationException">
    /// msiexec cannot extract the installer, or the installer does not contain <c>vatSys.exe</c>.
    /// </exception>
    [SupportedOSPlatform("windows")]
    public static async Task<AbsolutePath> FindOrDownloadVatSys()
    {
        var installedPath = Registry.GetValue(ExtensionBuildTasks.VatSysRegistryKey, "Path", null) as string;
        if (!string.IsNullOrEmpty(installedPath))
        {
            var installedExePath = (AbsolutePath)installedPath / "bin" / "vatSys.exe";
            if (installedExePath.FileExists())
            {
                Log.Information("Using the vatSys.exe that is installed: {Path}", installedExePath);
                return installedExePath;
            }
        }

        var setupDirectory = FalloutBuild.TemporaryDirectory / "vatsys-setup";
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

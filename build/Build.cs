using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.Versioning;
using Fallout.Common;
using Fallout.Common.CI.GitHubActions;
using Fallout.Common.Git;
using Fallout.Common.IO;
using Fallout.Common.Tools.DotNet;
using Fallout.Common.Tools.Git;
using Fallout.Common.Tools.GitHub;
using Fallout.Common.Tools.ILRepack;
using Microsoft.Win32;
using Octokit;
using Serilog;
using VatSysExtensions.Fallout;

[SupportedOSPlatform("Windows")]
[GitHubActions(
    "build",
    GitHubActionsImage.WindowsLatest,
    OnPushBranches = ["main"],
    OnPullRequestBranches = ["main"],
    InvokedTargets = [nameof(Compile), nameof(RepackPlugin)],
    FetchDepth = 0)]
[GitHubActions(
    "release",
    GitHubActionsImage.WindowsLatest,
    OnPushTags = ["v*"],
    InvokedTargets = [nameof(Publish), nameof(Release)],
    ImportSecrets = [nameof(GitHubToken)],
    EnableGitHubToken = true,
    FetchDepth = 0,
    WritePermissions = [GitHubActionsPermissions.Contents, GitHubActionsPermissions.IdToken],
    // Fallout cannot add the NuGet/login step that gets the API key for trusted publishing. Edit release.yml by hand.
    AutoGenerate = false)]
class Build : FalloutBuild
{
    public static int Main () => Execute<Build>(x => x.Compile);

    [Parameter("Configuration to build - Default is 'Debug' (local) or 'Release' (server)")]
    readonly Configuration Configuration = IsLocalBuild ? Configuration.Debug : Configuration.Release;

    [Parameter("GitHub token for creating releases")]
    [Secret]
    readonly string GitHubToken;

    // nuget.org trusted publishing: the NuGet/login step of the release workflow changes the OIDC token of the workflow
    // into this API key. The key is valid for a short time only.
    [Parameter("Short-lived API key from nuget.org trusted publishing")]
    [Secret]
    readonly string NuGetApiKey;

    [Parameter("Name of the vatSys profile to install the plugins and the extensions to. If empty, they are installed to " +
        "the vatSys plugins directory for all the profiles (usually in Program Files).")]
    readonly string ProfileName;

    [GitRepository]
    readonly GitRepository GitRepository;

    // The NuGet packages. Each name is the name of the project directory and the project.
    static readonly string[] Libraries =
    [
        "VatSysExtensions.Core",
        "VatSysExtensions.Hosting",
        "VatSysExtensions.Messaging",
        "VatSysExtensions.Messaging.MediatR",
        "VatSysExtensions.Wpf"
    ];

    // The NuGet packages for build projects. They target the build framework, thus they are packed, but not compiled
    // with the other libraries into the same output directory.
    static readonly string[] BuildLibraries = ["VatSysExtensions.Fallout"];
    AbsolutePath BuildOutputDirectory => TemporaryDirectory / "build";
    AbsolutePath PackageOutputDirectory => TemporaryDirectory / "package";

    // The plugins. Each name is the name of the project directory, the project, and the assembly.
    static readonly string[] Plugins = ["EurocatMenusExtension", "TagListExtension", "VatSysExtensionHost"];

    // The plugins that are extensions. Only the vatSys Extension Host starts them.
    static readonly string[] Extensions = ["EurocatMenusExtension", "TagListExtension"];

    const string HarmonyAssemblyFileName = "0Harmony.dll";

    // The extension packages and the plugin zip files that the release uploads
    AbsolutePath PluginArtifactsDirectory => TemporaryDirectory / "plugin-artifacts";

    // vatSys paths
    [Parameter("Path to the vatSys installation")]
    AbsolutePath VatSysPath { get; }
    AbsolutePath VatSysSetupDirectory => TemporaryDirectory / "vatsys-setup";
    AbsolutePath VatSysExePath => VatSysPath ?? VatSysSetupDirectory / "bin" / "vatSys.exe";

    public Target CheckVersion => _ => _
        .Description("Prints the semantic version that will be assigned to the binaries.")
        .Unlisted()
        .Executes(() => Log.Information("Version: {Version}", GetSemanticVersion()));

    Target DownloadVatSys => _ => _
        .OnlyWhenStatic(() => VatSysPath == null && !VatSysExePath.FileExists())
        .Executes(async () =>
        {
            var vatSysSetupUrl = "https://vatsys.sawbe.com/downloads/vatSysSetup.zip";
            var zipPath = TemporaryDirectory / "vatSysSetup.zip";
            var msiPath = TemporaryDirectory / "vatSysSetup.msi";

            Log.Information("Downloading vatSys from {Url}", vatSysSetupUrl);
            using var httpClient = new HttpClient();
            var response = await httpClient.GetAsync(vatSysSetupUrl);
            response.EnsureSuccessStatusCode();
            await using var fileStream = File.Create(zipPath);
            await response.Content.CopyToAsync(fileStream);
            fileStream.Close();

            Log.Information("Extracting vatSysSetup.zip");
            ZipFile.ExtractToDirectory(zipPath, TemporaryDirectory, overwriteFiles: true);

            Log.Information("Extracting vatSysSetup.msi");
            VatSysSetupDirectory.CreateOrCleanDirectory();

            // Use msiexec to extract the MSI contents
            var msiExtractProcess = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "msiexec",
                Arguments = $"/a \"{msiPath}\" /qn TARGETDIR=\"{VatSysSetupDirectory}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });

            if (msiExtractProcess != null)
            {
                await msiExtractProcess.WaitForExitAsync();
                if (msiExtractProcess.ExitCode != 0)
                {
                    var error = await msiExtractProcess.StandardError.ReadToEndAsync();
                    throw new Exception($"Failed to extract MSI: {error}");
                }
            }

            if (!VatSysExePath.FileExists())
                throw new Exception($"vatSys.exe not found at {VatSysExePath}");

            Log.Information("vatSys.exe extracted to {Path}", VatSysExePath);
        });

    Target Compile => _ => _
        .Description("Compiles the libraries")
        .DependsOn(DownloadVatSys)
        .Executes(() =>
        {
            Log.Information(
                "Building with configuration {Configuration} to {OutputDirectory}",
                Configuration,
                BuildOutputDirectory);

            foreach (var library in Libraries)
            {
                DotNetTasks.DotNetBuild(s => s
                    .SetProjectFile(GetProjectPath(library))
                    .SetConfiguration(Configuration)
                    .SetOutputDirectory(BuildOutputDirectory)
                    .SetProperty("VatSysPath", VatSysExePath.Parent.Parent));
            }
        });

    Target Pack => _ => _
        .Description("Creates the NuGet packages.")
        .DependsOn(DownloadVatSys)
        .Requires(() => Configuration == Configuration.Release)
        .Executes(() =>
        {
            var version = GetSemanticVersion();
            PackageOutputDirectory.CreateOrCleanDirectory();

            Log.Information("Packing version {Version} to {OutputDirectory}", version, PackageOutputDirectory);
            foreach (var library in Libraries.Concat(BuildLibraries))
            {
                DotNetTasks.DotNetPack(s => s
                    .SetProject(GetProjectPath(library))
                    .SetConfiguration(Configuration)
                    .SetOutputDirectory(PackageOutputDirectory)
                    .SetProperty("PackageVersion", version)
                    .SetProperty("VatSysPath", VatSysExePath.Parent.Parent));
            }
        });

    Target CompilePlugin => _ => _
        .Description("Compiles the plugins")
        .DependsOn(DownloadVatSys)
        .Executes(() =>
        {
            foreach (var plugin in Plugins)
            {
                var outputDirectory = GetPluginBuildOutputDirectory(plugin);
                Log.Information(
                    "Building {Plugin} with configuration {Configuration} to {OutputDirectory}",
                    plugin,
                    Configuration,
                    outputDirectory);

                DotNetTasks.DotNetBuild(s => s
                    .SetProjectFile(GetProjectPath(plugin))
                    .SetConfiguration(Configuration)
                    .SetOutputDirectory(outputDirectory)
                    .SetProperty("VatSysPath", VatSysExePath.Parent.Parent));
            }
        });

    Target RepackPlugin => _ => _
        .Description("Merges the dependencies into each plugin assembly with ILRepack.")
        .DependsOn(CompilePlugin)
        .Executes(() =>
        {
            foreach (var plugin in Plugins)
                RepackPluginAssembly(plugin);
        });

    Target Uninstall => _ => _
        .Description("Uninstalls the plugins and the extensions from the profile, or from the vatSys plugins directory.")
        .Executes(() => RunWithFileAccess(() =>
        {
            Configuration[] configurations = [Configuration.Debug, Configuration.Release];
            foreach (var plugin in Plugins)
            {
                foreach (var configuration in configurations)
                {
                    var pluginDirectory = GetPluginsDirectory() / GetPluginDirectoryName(plugin, configuration);
                    pluginDirectory.DeleteDirectory();
                    Log.Information("Plugin uninstalled from {Directory}", pluginDirectory);
                }
            }
        }));

    Target Install => _ => _
        .Description("Installs the plugins and the extensions to the profile, or to the vatSys plugins directory.")
        .DependsOn(RepackPlugin)
        .DependsOn(Uninstall)
        .Executes(() => RunWithFileAccess(() =>
        {
            foreach (var plugin in Plugins)
            {
                // CreateOrCleanDirectory also creates the parent directories
                var pluginDirectory = GetPluginsDirectory() / GetPluginDirectoryName(plugin, Configuration);
                pluginDirectory.CreateOrCleanDirectory();
                
                foreach (var file in GetPluginBuildOutputDirectory(plugin).GetFiles())
                    file.CopyToDirectory(pluginDirectory, ExistsPolicy.MergeAndOverwrite);

                Log.Information("Plugin installed to {PluginDirectory}", pluginDirectory);
            }
        }));

    Target PackagePlugin => _ => _
        .Description("Bundles each extension into a .vsext package, and each other plugin into a zip archive.")
        .DependsOn(RepackPlugin)
        .Requires(() => Configuration == Configuration.Release)
        .Executes(() =>
        {
            PluginArtifactsDirectory.CreateOrCleanDirectory();
            foreach (var plugin in Plugins)
            {
                if (Extensions.Contains(plugin))
                {
                    ExtensionBuildTasks.Pack(
                        GetPluginBuildOutputDirectory(plugin),
                        PluginArtifactsDirectory,
                        GetSemanticVersion());
                    continue;
                }

                var packageDirectory = GetPluginPackageDirectory(plugin);
                var zipPath = PluginArtifactsDirectory / $"{plugin}.{GetSemanticVersion()}.zip";
                packageDirectory.CreateOrCleanDirectory();

                var files = GetPluginBuildOutputDirectory(plugin).GetFiles().Where(f => f.Extension != ".pdb");
                foreach (var file in files)
                    file.CopyToDirectory(packageDirectory, ExistsPolicy.MergeAndOverwrite);

                Log.Information("Packaging {OutputDirectory} to {ZipPath}", packageDirectory, zipPath);
                packageDirectory.ZipTo(zipPath);
            }
        });

    Target Publish => _ => _
        .Description("Pushes the NuGet packages to nuget.org.")
        .DependsOn(Pack)
        .Requires(() => NuGetApiKey)
        .Requires(() => Configuration == Configuration.Release)
        .Executes(() =>
        {
            const string feedUrl = "https://api.nuget.org/v3/index.json";

            foreach (var packagePath in PackageOutputDirectory.GlobFiles("*.nupkg"))
            {
                Log.Information("Pushing {Package} to {FeedUrl}", packagePath.Name, feedUrl);
                DotNetTasks.DotNetNuGetPush(s => s
                    .SetTargetPath(packagePath)
                    .SetSource(feedUrl)
                    .SetApiKey(NuGetApiKey));
            }
        });

    Target Release => _ => _
        .Description("Creates a GitHub release with the NuGet packages and the plugins attached.")
        .DependsOn(Pack, PackagePlugin)
        .Requires(() => GitHubToken)
        .Requires(() => GitRepository)
        .Requires(() => Configuration == Configuration.Release)
        .Executes(async () =>
        {
            var version = GetSemanticVersion();
            var tagName = $"v{version}";

            Log.Information("Creating GitHub release {TagName}", tagName);

            var credentials = new Credentials(GitHubToken);
            var githubClient = new GitHubClient(new ProductHeaderValue("fallout-build"))
            {
                Credentials = credentials
            };

            var repositoryOwner = GitRepository.GetGitHubOwner();
            var repositoryName = GitRepository.GetGitHubName();

            var newRelease = new NewRelease(tagName)
            {
                Name = version,
                Draft = false,
                Prerelease = false,
                GenerateReleaseNotes = true
            };

            var release = await githubClient.Repository.Release.Create(repositoryOwner, repositoryName, newRelease);
            Log.Information("Release created: {ReleaseUrl}", release.HtmlUrl);

            foreach (var packagePath in PackageOutputDirectory.GlobFiles("*.nupkg"))
            {
                using var packageStream = File.OpenRead(packagePath);
                var assetUpload = new ReleaseAssetUpload
                {
                    FileName = packagePath.Name,
                    ContentType = "application/octet-stream",
                    RawData = packageStream
                };

                var asset = await githubClient.Repository.Release.UploadAsset(release, assetUpload);
                Log.Information("Package asset uploaded: {AssetUrl}", asset.BrowserDownloadUrl);
            }

            // The .vsext packages are zip files too
            foreach (var artifactPath in PluginArtifactsDirectory.GetFiles())
            {
                using var artifactStream = File.OpenRead(artifactPath);
                var artifactUpload = new ReleaseAssetUpload
                {
                    FileName = artifactPath.Name,
                    ContentType = "application/zip",
                    RawData = artifactStream
                };

                var artifact = await githubClient.Repository.Release.UploadAsset(release, artifactUpload);
                Log.Information("Plugin asset uploaded: {AssetUrl}", artifact.BrowserDownloadUrl);
            }
        });

    // Merges the dependencies of the plugin into the plugin assembly, and deletes the merged files. Harmony stays a separate
    // file, because the copies of Harmony share their state through it.
    void RepackPluginAssembly(string plugin)
    {
        var outputDirectory = GetPluginBuildOutputDirectory(plugin);
        var mainAssembly = outputDirectory / $"{plugin}.dll";
        if (!mainAssembly.FileExists())
            throw new Exception($"Main assembly not found: {mainAssembly}");

        var assembliesToMerge = outputDirectory
            .GlobFiles("*.dll")
            .Where(a => a != mainAssembly && a.Name != HarmonyAssemblyFileName)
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

    // Each plugin has its own directories, so that each plugin has its own binary and zip archive
    AbsolutePath GetPluginBuildOutputDirectory(string plugin) => TemporaryDirectory / "build-plugin" / plugin;

    AbsolutePath GetProjectPath(string library) => RootDirectory / "source" / library / $"{library}.csproj";

    AbsolutePath GetPluginPackageDirectory(string plugin) => TemporaryDirectory / "package-plugin" / plugin;


    // The Debug and the Release plugins have different directories, so that both can be installed
    static string GetPluginDirectoryName(string plugin, Configuration configuration)
    {
        return configuration == Configuration.Debug ? $"{plugin} - Debug" : plugin;
    }

    // vatSys loads the plugins from <profile>\Plugins, and from <vatSys directory>\bin\Plugins for all the profiles.
    // The extension host loads the extensions from the same directories.
    AbsolutePath GetPluginsDirectory()
    {
        if (!string.IsNullOrEmpty(ProfileName))
        {
            var documentsPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            return (AbsolutePath)Path.Combine(documentsPath, "vatSys Files", "Profiles", ProfileName, "Plugins");
        }

        return GetInstalledVatSysDirectory() / "bin" / "Plugins";
    }

    // Usually the vatSys directory is in Program Files. Only an administrator can change the files in it.
    static void RunWithFileAccess(Action action)
    {
        try
        {
            action();
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new Exception(
                $"Cannot change the plugins directory: {ex.Message} Run the build again as an administrator, or use " +
                "--profile-name to install the plugins to a profile.",
                ex);
        }
    }

    // The vatSys installation that the plugins are installed to. VatSysPath is the path of vatSys.exe, in
    // <vatSys directory>\bin. Without it, the vatSys installer writes the directory to the registry.
    AbsolutePath GetInstalledVatSysDirectory()
    {
        if (VatSysPath != null)
            return VatSysPath.Parent.Parent;

        var path = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Sawbe\vatSys", "Path", null) as string;
        return string.IsNullOrEmpty(path)
            ? throw new Exception("Cannot find vatSys. Set the VatSysPath parameter to the path of vatSys.exe.")
            : (AbsolutePath)path;
    }

    // The version is the tag on the current commit (for example, v1.2.3 gives 1.2.3). A commit with no tag is a local
    // build.
    string GetSemanticVersion()
    {
        var exactTag = GitTasks.Git("tag --points-at HEAD")
            .Select(o => o.Text.Trim())
            .FirstOrDefault(t => t.StartsWith("v"));

        return exactTag != null ? exactTag.TrimStart('v') : "0.0.0-local";
    }
}

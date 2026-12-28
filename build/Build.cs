using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using Fallout.Common;
using Fallout.Common.CI.GitHubActions;
using Fallout.Common.Git;
using Fallout.Common.IO;
using Fallout.Common.Tooling;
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
    InvokedTargets = [nameof(Compile), nameof(Test), nameof(RepackPlugin)],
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
        "VatSysExtensions.Alerts",
        "VatSysExtensions.Core",
        "VatSysExtensions.Hosting",
        "VatSysExtensions.Messaging",
        "VatSysExtensions.Messaging.MediatR",
        "VatSysExtensions.Wpf"
    ];

    // The NuGet packages for build projects. They target the build framework, thus they are packed, but not compiled
    // with the other libraries into the same output directory.
    static readonly string[] BuildLibraries = ["VatSysExtensions.Fallout"];
    // The test projects. Each name is the name of the project directory and the project.
    static readonly string[] TestProjects = ["VatSysExtensionHost.Tests", "VatSysExtensions.Alerts.Tests"];

    AbsolutePath BuildOutputDirectory => TemporaryDirectory / "build";
    AbsolutePath PackageOutputDirectory => TemporaryDirectory / "package";

    // A build of a plugin project. Name is the name of the assembly, and of its directory in the plugins directory. An
    // extension build is packaged as a .vsext file, and the other builds as zip files. BuildAsPlugin builds an example
    // extension as a normal vatSys plugin.
    record PluginBuild(string Project, string Name, bool IsExtension, bool BuildAsPlugin = false);

    // The examples build as an extension and as a plugin, so that the user can choose one
    static readonly PluginBuild[] PluginBuilds =
    [
        new("VatSysExtensionHost", "VatSysExtensionHost", IsExtension: false),
        new("EurocatMenusExtension", "EurocatMenusExtension", IsExtension: true),
        new("EurocatMenusExtension", "EurocatMenusPlugin", IsExtension: false, BuildAsPlugin: true),
        new("TagListExtension", "TagListExtension", IsExtension: true),
        new("TagListExtension", "TagListPlugin", IsExtension: false, BuildAsPlugin: true),
        new("EtoAlertExtension", "EtoAlertExtension", IsExtension: true),
        new("EtoAlertExtension", "EtoAlertPlugin", IsExtension: false, BuildAsPlugin: true)
    ];

    [Parameter("Install the plugin builds of the examples, in place of the extension builds")]
    readonly bool InstallExamplesAsPlugins;

    const string HarmonyAssemblyFileName = "0Harmony.dll";

    // The extension packages and the plugin zip files that the release uploads
    AbsolutePath PluginArtifactsDirectory => TemporaryDirectory / "plugin-artifacts";

    // vatSys paths
    [Parameter("Path to vatSys.exe. If empty, the build uses the vatSys that is installed, or downloads vatSys.")]
    AbsolutePath VatSysPath { get; }

    // The vatSys.exe that the projects reference. FindVatSys sets it.
    AbsolutePath VatSysExePath;

    public Target CheckVersion => _ => _
        .Description("Prints the semantic version that will be assigned to the binaries.")
        .Unlisted()
        .Executes(() => Log.Information("Version: {Version}", GetSemanticVersion()));

    Target FindVatSys => _ => _
        .Unlisted()
        // Keep the block body. With an expression body, the lambda returns Task<AbsolutePath>, and C# chooses
        // Executes<T>(Func<T>), which does not wait for the task: the other targets then build before the download ends.
        .Executes(async () =>
        {
            VatSysExePath = VatSysPath ?? await VatSysBuildTasks.FindOrDownloadVatSys();
        });

    Target Compile => _ => _
        .Description("Compiles the libraries")
        .DependsOn(FindVatSys)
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
                    .SetProperty("VatSysExePath", VatSysExePath));
            }
        });

    Target Test => _ => _
        .Description("Runs the tests")
        .DependsOn(FindVatSys)
        .Executes(() =>
        {
            foreach (var project in TestProjects)
            {
                DotNetTasks.DotNetTest(s => s
                    .SetProjectFile(GetProjectPath(project))
                    .SetConfiguration(Configuration)
                    .SetProperty("VatSysExePath", VatSysExePath));
            }
        });

    Target Pack => _ => _
        .Description("Creates the NuGet packages.")
        .DependsOn(FindVatSys, Test)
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
                    .SetProperty("VatSysExePath", VatSysExePath));
            }
        });

    Target CompilePlugin => _ => _
        .Description("Compiles the plugins")
        .DependsOn(FindVatSys)
        .Executes(() =>
        {
            foreach (var build in PluginBuilds)
                CompilePluginBuild(build);
        });

    Target RepackPlugin => _ => _
        .Description("Merges the dependencies into each plugin assembly with ILRepack.")
        .DependsOn(CompilePlugin)
        .Executes(() =>
        {
            foreach (var build in PluginBuilds)
                RepackPluginAssembly(build.Name);
        });

    Target Uninstall => _ => _
        .Description("Uninstalls the plugins and the extensions from the profile, or from the vatSys plugins directory.")
        .Executes(() => RunWithFileAccess(() =>
        {
            foreach (var build in PluginBuilds)
                UninstallBuild(build);
        }));

    Target Install => _ => _
        .Description("Installs the plugins and the extensions to the profile, or to the vatSys plugins directory.")
        .DependsOn(RepackPlugin)
        .DependsOn(Uninstall)
        .Executes(() => RunWithFileAccess(() =>
        {
            foreach (var build in GetBuildsToInstall())
            {
                if (build.IsExtension)
                {
                    InstallExtensionBuild(build);
                    continue;
                }

                // CreateOrCleanDirectory also creates the parent directories
                var pluginDirectory = GetPluginsDirectory() / GetPluginDirectoryName(build.Name, Configuration);
                pluginDirectory.CreateOrCleanDirectory();

                foreach (var file in GetPluginBuildOutputDirectory(build.Name).GetFiles())
                    file.CopyToDirectory(pluginDirectory, ExistsPolicy.MergeAndOverwrite);

                Log.Information("Plugin installed to {PluginDirectory}", pluginDirectory);
            }
        }));

    // Builds and installs only the extension builds of the examples. The host and the other installed extensions stay
    // as they are. vatSys does not lock a package, thus this target can run while vatSys runs, and the extension host
    // can reload the new builds.
    Target InstallExamples => _ => _
        .Description("Installs only the example extensions to the profile, or to the vatSys plugins directory.")
        .DependsOn(FindVatSys)
        .Executes(() =>
        {
            var examples = ExampleExtensionBuilds.ToList();
            foreach (var build in examples)
            {
                CompilePluginBuild(build);
                RepackPluginAssembly(build.Name);
            }

            RunWithFileAccess(() =>
            {
                // Do not install both builds of an example, because they use the same mailbox, and vatSys would run
                // both. vatSys locks the files of a plugin build that it loaded, thus close vatSys first if a plugin
                // build is installed.
                foreach (var build in PluginBuilds.Where(build => build.BuildAsPlugin))
                    UninstallBuild(build);

                foreach (var build in examples)
                {
                    UninstallBuild(build);
                    InstallExtensionBuild(build);
                }
            });
        });

    Target PackagePlugin => _ => _
        .Description("Bundles each extension into a .vsext package, and each other plugin into a zip archive.")
        .DependsOn(RepackPlugin, Test)
        .Requires(() => Configuration == Configuration.Release)
        .Executes(() =>
        {
            PluginArtifactsDirectory.CreateOrCleanDirectory();
            foreach (var build in PluginBuilds)
            {
                if (build.IsExtension)
                {
                    ExtensionBuildTasks.Pack(
                        GetPluginBuildOutputDirectory(build.Name),
                        PluginArtifactsDirectory,
                        build.Name,
                        GetSemanticVersion());
                    continue;
                }

                var packageDirectory = GetPluginPackageDirectory(build.Name);
                var zipPath = PluginArtifactsDirectory / $"{build.Name}.{GetSemanticVersion()}.zip";
                packageDirectory.CreateOrCleanDirectory();

                var files = GetPluginBuildOutputDirectory(build.Name).GetFiles().Where(f => f.Extension != ".pdb");
                foreach (var file in files)
                    file.CopyToDirectory(packageDirectory, ExistsPolicy.MergeAndOverwrite);

                // Windows blocks the files that the users download. The script unblocks the DLL files of the plugin.
                (RootDirectory / "unblock-dlls.bat").CopyToDirectory(packageDirectory, ExistsPolicy.FileOverwrite);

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
        .Description("Creates a GitHub release with the plugins and the extensions attached.")
        .DependsOn(PackagePlugin)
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

    // The host, and the examples as extensions or as plugins. Do not install both builds of an example, because they
    // use the same mailbox, and vatSys would run both.
    IEnumerable<PluginBuild> GetBuildsToInstall() =>
        PluginBuilds.Where(build => build.IsExtension
            ? !InstallExamplesAsPlugins
            : !build.BuildAsPlugin || InstallExamplesAsPlugins);

    // The extension builds of the examples. The host is not an extension.
    IEnumerable<PluginBuild> ExampleExtensionBuilds => PluginBuilds.Where(build => build.IsExtension);

    void CompilePluginBuild(PluginBuild build)
    {
        var outputDirectory = GetPluginBuildOutputDirectory(build.Name);
        Log.Information(
            "Building {Plugin} with configuration {Configuration} to {OutputDirectory}",
            build.Name,
            Configuration,
            outputDirectory);

        DotNetTasks.DotNetBuild(s =>
        {
            s = s
                .SetProjectFile(GetProjectPath(build.Project))
                .SetConfiguration(Configuration)
                .SetOutputDirectory(outputDirectory)
                .SetProperty("VatSysExePath", VatSysExePath)
                .SetProperty("BuildAsPlugin", build.BuildAsPlugin);

            // The plugin build has a different assembly name. Give it its own obj directory, so that it does
            // not use the files that WPF generated for the extension build. The path is relative, thus each
            // project (also the referenced libraries) gets its own directory.
            return build.BuildAsPlugin
                ? s.SetProperty("IntermediateOutputPath", $@"obj\{build.Name}\")
                : s;
        });
    }

    // vatSys locks the DLL files in the plugins directories until it closes, but it does not lock a package.
    // So the extension host can reload a new build of the extension while vatSys runs.
    void InstallExtensionBuild(PluginBuild build)
    {
        var installPackageDirectory = TemporaryDirectory / "install" / build.Name;
        installPackageDirectory.CreateOrCleanDirectory();
        var package = ExtensionBuildTasks.Pack(
            GetPluginBuildOutputDirectory(build.Name),
            installPackageDirectory,
            build.Name,
            GetSemanticVersion());
        ExtensionBuildTasks.Install(package, GetPluginDirectoryName(build.Name, Configuration), ProfileName);
    }

    // Removes the Debug and the Release builds
    void UninstallBuild(PluginBuild build)
    {
        Configuration[] configurations = [Configuration.Debug, Configuration.Release];
        foreach (var configuration in configurations)
        {
            if (build.IsExtension)
            {
                ExtensionBuildTasks.Uninstall(GetPluginDirectoryName(build.Name, configuration), ProfileName);
                continue;
            }

            var pluginDirectory = GetPluginsDirectory() / GetPluginDirectoryName(build.Name, configuration);
            pluginDirectory.DeleteDirectory();
            Log.Information("Plugin uninstalled from {Directory}", pluginDirectory);
        }
    }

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
            .SetLib(outputDirectory.ToString())
            // vatSys is not in the output directory: the projects do not copy it, because vatSys loads it
            .AddProcessAdditionalArguments($"--lib:\"{VatSysExePath.Parent}\""));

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

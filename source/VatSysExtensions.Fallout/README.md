# vatSys Extensions Fallout

[Fallout](https://github.com/Fallout-build/Fallout) build tasks for vatSys extensions.

Add the package to your build project:

```xml
<ItemGroup>
  <PackageReference Include="VatSysExtensions.Fallout" Version="..." />
</ItemGroup>
```

## Example

This build compiles the extension, makes the `.vsext` package, and installs the extension. If you do not give the path of `vatSys.exe`, the build downloads vatSys (for example, on a build server):

```csharp
class Build : FalloutBuild
{
    [Parameter("The version of the extension")]
    readonly string Version = "1.0.0";

    [Parameter("The vatSys profile to install the extension to. If empty, the extension is for all the profiles.")]
    readonly string ProfileName;

    [Parameter("The path of vatSys.exe. If empty, the build downloads vatSys.")]
    readonly AbsolutePath VatSysExePath;

    AbsolutePath OutputDirectory => TemporaryDirectory / "build";
    AbsolutePath ArtifactsDirectory => RootDirectory / "artifacts";

    // The project references vatSys.exe with the VatSysExePath property
    Target Compile => _ => _
        .Executes(async () =>
        {
            var vatSysExePath = await GetVatSysExePath();
            DotNetTasks.DotNetBuild(s => s
                .SetProjectFile(RootDirectory / "source" / "MyExtension" / "MyExtension.csproj")
                .SetConfiguration("Release")
                .SetOutputDirectory(OutputDirectory)
                .SetProperty("VatSysExePath", vatSysExePath));
        });

    // Makes artifacts/{id}-{version}.vsext
    Target Package => _ => _
        .DependsOn(Compile)
        .Executes(() => ExtensionBuildTasks.Pack(OutputDirectory, ArtifactsDirectory, Version));

    Target Install => _ => _
        .DependsOn(Compile)
        .Executes(() => ExtensionBuildTasks.Install(OutputDirectory, "My Extension", ProfileName));

    // The parameter, or a vatSys that the build downloaded before, or a vatSys that the build downloads now
    async Task<AbsolutePath> GetVatSysExePath()
    {
        if (VatSysExePath != null)
            return VatSysExePath;

        var setupDirectory = TemporaryDirectory / "vatsys-setup";
        var downloadedExePath = setupDirectory / "bin" / "vatSys.exe";
        return downloadedExePath.FileExists()
            ? downloadedExePath
            : await VatSysBuildTasks.DownloadVatSys(setupDirectory);
    }
}
```

Add an `extension.json` file to your extension project (see [The manifest](../VatSysExtensions.Hosting/README.md#the-manifest)). The `VatSysExtensions.Hosting` package copies it to the output directory when the project builds. `Pack` and `Install` read it from the output directory, and fail if it is not there.

The extension project must reference `vatSys.exe` with the `VatSysExePath` property:

```xml
<Reference Include="vatSys">
  <HintPath>$(VatSysExePath)</HintPath>
  <Private>False</Private>
</Reference>
```

## Tasks

| Task | Description |
|---|---|
| `VatSysBuildTasks.DownloadVatSys` | Downloads the vatSys installer, and extracts the vatSys files to the directory without an installation. Returns the path of `vatSys.exe`. Use it to compile against vatSys on a computer that does not have vatSys (for example, a build server). Windows only. |
| `ExtensionBuildTasks.Pack` | Makes `{id}-{version}.vsext` from the output directory. The directory must contain `extension.json`. The `extension.json` in the package gets the version that you give (a SemVer 2.0 version). The file in the output directory does not change. |
| `ExtensionBuildTasks.Install` | Copies the extension to `{plugins directory}\{directoryName}`. The manifest is copied as it is, with the version that it already has. |
| `ExtensionBuildTasks.Uninstall` | Deletes `{plugins directory}\{directoryName}`. |

The plugins directory is `<profile>\Plugins` if you give a profile name. Without a profile name, it is `<vatSys directory>\bin\Plugins`, for all the profiles. The tasks find the vatSys directory from the registry. The vatSys directory is usually in Program Files, thus the build must run as an administrator. If Windows does not allow the change, the tasks throw an `UnauthorizedAccessException` that tells you to run the build again as an administrator.

The package does not merge the dependencies of the extension. The extension host loads the dependencies from the directory of the extension. If you want one assembly, merge the dependencies in your own build (for example, with ILRepack) before `Pack`.

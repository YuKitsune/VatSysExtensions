# vatSys Extensions Fallout

[Fallout](https://github.com/Fallout-build/Fallout) build tasks for vatSys extensions.

Add the package to your build project:

```xml
<ItemGroup>
  <PackageReference Include="VatSysExtensions.Fallout" Version="..." />
</ItemGroup>
```

## Example

This build compiles the extension, makes the `.vsext` package, and installs the extension.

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
            // The parameter, or a vatSys that the build downloaded before or downloads now
            var vatSysExePath = VatSysExePath ?? await VatSysBuildTasks.FindOrDownloadVatSys();
            DotNetTasks.DotNetBuild(s => s
                .SetProjectFile(RootDirectory / "source" / "MyExtension" / "MyExtension.csproj")
                .SetConfiguration("Release")
                .SetOutputDirectory(OutputDirectory)
                .SetProperty("VatSysExePath", vatSysExePath));
        });

    // Makes artifacts/MyExtension.{version}.vsext
    Target Package => _ => _
        .DependsOn(Compile)
        .Executes(() => ExtensionBuildTasks.Pack(OutputDirectory, ArtifactsDirectory, "MyExtension", Version));

    // Installs <plugins directory>\MyExtension.vsext. Each build replaces the same file, so Reload in the Extension
    // Manager loads the new build.
    Target Install => _ => _
        .DependsOn(Package)
        .Executes(() => ExtensionBuildTasks.Install(
            ArtifactsDirectory / $"MyExtension.{Version}.vsext",
            "MyExtension",
            ProfileName));
}
```

Add an `extension.json` file to your extension project (see [The manifest](../VatSysExtensions.Hosting/README.md#the-manifest)).
The `VatSysExtensions.Hosting` package copies it to the output directory when the project builds.
`Pack` reads it from the output directory, and fails if it is not there.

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
| `VatSysBuildTasks.FindOrDownloadVatSys` | Returns the path of `vatSys.exe`: the vatSys that is installed (from the registry), or a vatSys that the task extracted before to `.fallout\temp\vatsys-setup`. If neither is there, the task downloads the vatSys installer, and extracts the vatSys files to that directory without an installation. So you can compile against vatSys on a computer that does not have vatSys (for example, a build server). To download a new version of vatSys, delete the directory. Windows only. |
| `ExtensionBuildTasks.Pack` | Makes `{extensionName}.{version}.vsext` from the output directory. The directory must contain `extension.json`. The `extension.json` in the package gets the version that you give (a SemVer 2.0 version). The file in the output directory does not change. |
| `ExtensionBuildTasks.Install` | Copies a `.vsext` package to `{plugins directory}\{fileName}.vsext`. If the file exists, the package replaces it. Use the same file name for each build, so that **Reload** in the Extension Manager loads the new build. The extension host does not load an extension from a directory. |
| `ExtensionBuildTasks.Uninstall` | Deletes `{plugins directory}\{fileName}.vsext`. |

We recommend these names for the release files, so that users can see which file is which:

- The extension: `{Name}Extension.{Version}.vsext`, for example `MaestroExtension.1.2.0.vsext`. Give `{Name}Extension` to `Pack` as the extension name.
- The plugin build: `{Name}Plugin.{Version}.zip`, for example `MaestroPlugin.1.2.0.zip`.

The plugins directory is `<profile>\Plugins` if you give a profile name.
Without a profile name, it is `<vatSys directory>\bin\Plugins`, for all the profiles.

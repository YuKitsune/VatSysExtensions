# vatSys Extensions Fallout

[Fallout](https://github.com/Fallout-build/Fallout) build tasks for vatSys extensions.

Add the package to your build project:

```xml
<ItemGroup>
  <PackageReference Include="VatSysExtensions.Fallout" Version="..." />
</ItemGroup>
```

Use the tasks in your targets:

```csharp
Target Package => _ => _
    .DependsOn(Compile)
    .Executes(() =>
    {
        ExtensionBuildTasks.Pack(OutputDirectory, ArtifactsDirectory, "1.2.3");
    });

Target Install => _ => _
    .DependsOn(Compile)
    // Without a profile name, the extension is installed for all the profiles
    .Executes(() => ExtensionBuildTasks.Install(OutputDirectory, "My Extension", ProfileName));
```

| Task | Description |
|---|---|
| `Pack` | Makes `{id}-{version}.vsext` from the output directory. The directory must contain `extension.json`. The `extension.json` in the package gets the version that you give (a SemVer 2.0 version). The file in the output directory does not change. |
| `Install` | Copies the extension to `{plugins directory}\{directoryName}`. The manifest is copied as it is, with the version that it already has. |
| `Uninstall` | Deletes `{plugins directory}\{directoryName}`. |

The plugins directory is `<profile>\Plugins` if you give a profile name. Without a profile name, it is `<vatSys directory>\bin\Plugins`, for all the profiles. The tasks find the vatSys directory from the registry. The vatSys directory is usually in Program Files, thus the build must run as an administrator. If Windows does not allow the change, the tasks throw an `UnauthorizedAccessException` that tells you to run the build again as an administrator.

The package does not merge the dependencies of the extension. The extension host loads the dependencies from the directory of the extension. If you want one assembly, merge the dependencies in your own build (for example, with ILRepack) before `Pack`.

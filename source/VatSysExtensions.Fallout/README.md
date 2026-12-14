# vatSys Extensions Fallout

[Fallout](https://github.com/Fallout-build/Fallout) build tasks for vatSys extensions.

Add the package to your build project. ILRepack is a tool, thus also download it:

```xml
<ItemGroup>
  <PackageReference Include="VatSysExtensions.Fallout" Version="..." />
  <PackageDownload Include="ILRepack" Version="[2.0.44]" />
</ItemGroup>
```

Use the tasks in your targets:

```csharp
Target Package => _ => _
    .DependsOn(Compile)
    .Executes(() =>
    {
        ExtensionBuildTasks.Repack(OutputDirectory, "MyExtension.dll");
        ExtensionBuildTasks.Pack(OutputDirectory, ArtifactsDirectory, "1.2.3");
    });

Target Install => _ => _
    .DependsOn(Compile)
    .Executes(() => ExtensionBuildTasks.Install(OutputDirectory, ProfileName, "My Extension"));
```

| Task | Description |
|---|---|
| `Repack` | Merges the dependencies into the main assembly with ILRepack. Harmony (`0Harmony.dll`) stays a separate file. |
| `Pack` | Makes `{id}-{version}.vsext` from the output directory. The directory must contain `extension.json`. The `extension.json` in the package gets the version that you give (a SemVer 2.0 version). The file in the output directory does not change. |
| `Install` | Copies the extension to `<profile>\Extensions\{directoryName}`. The manifest is copied as it is, with the version that it already has. |
| `Uninstall` | Deletes `<profile>\Extensions\{directoryName}`. |

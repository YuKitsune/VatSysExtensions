# vatSys Extensions Hosting

Hosting framework for creating vatSys extensions.

```shell
dotnet add package VatSysExtensions.Hosting
```

## What is an extension?

A vatSys **plugin** is a class that implements `IPlugin`. vatSys loads plugins once when it starts. vatSys alone cannot stop or unload a plugin. To use a new build of a plugin, you must restart vatSys.

An **extension** is a class that implements `IExtension`. The [vatSys Extension Host](../VatSysExtensionHost) loads the extensions. The extension host is a normal vatSys plugin. It starts the extensions when vatSys starts, and it can stop, start, and reload each extension while vatSys runs.

```mermaid
flowchart LR
    vatSys["vatSys"]

    subgraph Plugins["Plugins (IPlugin)"]
        Plugin["A plugin"]
        Host["vatSys Extension Host"]
    end

    subgraph Extensions["Extensions (IExtension)"]
        ExtensionA["An extension"]
        ExtensionB["Another extension"]
    end

    vatSys -- "Loads one time, when vatSys starts" --> Plugin
    vatSys -- "Loads one time, when vatSys starts" --> Host
    Host -- "Starts, stops, and reloads while vatSys runs" --> ExtensionA
    Host -- "Starts, stops, and reloads while vatSys runs" --> ExtensionB
```

Both are in the vatSys plugin directories, and both can use the other VatSysExtensions packages.

To use extensions, install the extension host (see [its README](../VatSysExtensionHost)), and put each extension in a vatSys plugin directory: `<profile>\Plugins` or `<vatSys directory>\bin\Plugins`.

## The extension class

Implement `IExtension`. The class must have a public constructor that has no parameters. The extension assembly must have exactly one class that implements `IExtension`.

```csharp
public class MyExtension : IExtension
{
    public void ConfigureExtension(IServiceCollection services, ExtensionContext context)
    {
        // Add the services of the extension
    }

    public Task StartAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken) { ... }

    public Task StopAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken) { ... }
}
```

Each start uses a new instance of the class and a new service collection. The service collection already contains:

- The logging services. The logs show in the Extension Manager.
- `ExtensionContext`, which gives the extension ID and the path of the extension assembly. `ConfigureExtension` also gets it as a parameter, for the services that need it before the service provider is available.
- `IVatSysEvents` and `ICustomItemRegistry`, which give the vatSys updates (`OnFDRUpdate` and `OnRadarTrackUpdate`) and the custom label items and strip items. See [VatSysExtensions.Core](../VatSysExtensions.Core#vatsys-updates-and-custom-items).

The extension host calls `ConfigureExtension`, then `StartAsync`, and then `StopAsync`. After the extension is stopped, it disposes the service provider. It calls all the methods on the UI thread.

`StopAsync` must undo all that `StartAsync` did. For example, close the windows, remove the menu items, remove the Harmony patches, and unsubscribe from the static events (such as `MMI.SelectedTrackChanged` and `Application.Idle`). If it does not, the old build continues to run at the same time as the new build.

When the extension starts to stop, the extension host removes the `IVatSysEvents` callbacks and the `ICustomItemRegistry` providers, before it calls `StopAsync`.

## The manifest

Add an `extension.json` file (the manifest) to the extension project:

```json
{
  "schemaVersion": "1.0.0",
  "id": "dev.example.my-extension",
  "name": "My Extension",
  "version": "1.0.0",
  "developer": "Example Developer",
  "description": "Does a useful thing.",
  "license": "MIT",
  "links": {
    "homepage": "https://example.com/my-extension"
  },
  "entryAssembly": "MyExtension.dll"
}
```

When the project builds, the `VatSysExtensions.Hosting` package copies `extension.json` to the output directory. When you package the extension, the `Pack` task of the [`VatSysExtensions.Fallout`](../VatSysExtensions.Fallout) package sets the version in the manifest of the package.

> [!NOTE]
> The build does not set a version on the assembly. The manifest is the only place that has the version of the extension.

| Property | Required | Description |
|---|---|---|
| `schemaVersion` | Yes | The version of the manifest format, as a SemVer 2.0 version. The extension host reads the versions `1.x.x`. Use `1.0.0`. |
| `id` | Yes | Identifies the extension. Use a reverse DNS name. Only one extension with the same ID can run at a time. |
| `name` | Yes | The name that the Extension Manager shows. |
| `version` | Yes | The version of the extension. It must be a SemVer 2.0 version. |
| `entryAssembly` | Yes | The path of the assembly that contains the extension class, relative to `extension.json`. It must be in the directory of `extension.json`. |
| `developer` | No | The person or the organisation that makes the extension. |
| `description` | No | What the extension does. |
| `license` | No | The license of the extension (for example, an SPDX expression). |
| `links` | No | Links about the extension. The key is the type of the link (for example, `homepage`). |
| `icon` | No | The path of the icon, relative to `extension.json`. |
| `dependencies` | No | The other extensions that this extension needs. The key is the ID, and the value is a NuGet version range (for example, `[1.0.0, 2.0.0)`). The extension host starts the dependencies first. |

## Packaging

An extension is a directory that contains `extension.json` and the extension files, or a `.vsext` package. A `.vsext` package is a zip file of that directory, with `extension.json` at its root.

Put the dependencies of the extension in the same directory as the extension assembly. The extension host loads them from that directory, and other extensions can use different versions of the same dependencies. You can also merge the dependencies into the extension assembly (for example, with ILRepack).

The [`VatSysExtensions.Fallout`](../VatSysExtensions.Fallout) package has build tasks that make the `.vsext` package, and install the extension to a profile.

Name the package `{Name}Extension.{Version}.vsext` (for example, `MaestroExtension.1.2.0.vsext`). If you also ship the extension as a plugin, name the plugin zip `{Name}Plugin.{Version}.zip` (for example, `MaestroPlugin.1.2.0.zip`). Then users can see which file is the extension and which is the plugin.

## Ship an extension as a plugin

Some users do not use the vatSys Extension Host. To give them a normal vatSys plugin from the same code, inherit from `ExtensionToPluginAdapter<TExtension>`, and export the class for vatSys:

```csharp
#if PLUGIN
[Export(typeof(IPlugin))]
public class Plugin() : ExtensionToPluginAdapter<Extension>("dev.example.my-extension", "My Extension");
#endif
```

The adapter runs the extension as a plugin, with the same services as in the extension host:

- The extension starts when the vatSys message loop is idle for the first time, and stops when vatSys closes. vatSys cannot unload a plugin, thus you cannot stop or reload it while vatSys runs.
- The logs go to `System.Diagnostics.Trace`, because vatSys has no log for the plugins. If the start fails, the vatSys error window shows the error.
- The adapter implements `ILabelPlugin` and `IStripPlugin`. It calls the `IVatSysEvents` callbacks, and asks the providers in `ICustomItemRegistry`, as the extension host does.
- `ExtensionContext.AssemblyPath` is the path of the plugin assembly.

Build the plugin separately from the extension, with a symbol that adds the class (for example, `PLUGIN`). Do not install both builds at the same time: vatSys would run the extension two times. The [example extensions](../TagListExtension) build as both, with the `BuildAsPlugin` MSBuild property.

## Notes

- .NET Framework cannot unload an assembly. The extension host loads the assemblies from bytes, so that the files are not locked. The assemblies stay in memory until vatSys closes. Thus, each load uses more memory.
- An assembly that is loaded from bytes has no location. Use `ExtensionContext.AssemblyPath`, and not `Assembly.Location`.
- The extension host finds the types by their full names. Do not rename the VatSysExtensions.Hosting namespace when you merge VatSysExtensions.Hosting into your extension.
- When vatSys closes, the extension host calls `StopAsync`, but it does not wait for it.

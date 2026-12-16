# vatSys Extension Host

A vatSys plugin that loads the extensions, and starts and stops them while vatSys runs.

See [Extensions](../../README.md#extensions) to make an extension that the extension host can load.

## Install an extension

Put the extension in one of these directories:

| Directory | The extension is for |
|---|---|
| `<profile>\Plugins` | Only that profile. |
| `<vatSys directory>\bin\Plugins` | All the profiles. |

An extension is a `.vsext` package, or a directory that contains an `extension.json` file and the extension files. The extension host searches the directories in the sequence of the table. If two directories contain the same version of an extension, the extension host uses the first one.

> [!NOTE]
> vatSys loads each `.dll` file in these directories, and locks it until vatSys closes. Use a `.vsext` package: vatSys ignores it, and the extension host can reload it. An extension directory works too, but you cannot replace its files while vatSys runs.

A `.vsext` package is a zip file with `extension.json` at its root. The extension host extracts each package to `%LOCALAPPDATA%\VatSysExtensions\Packages`. It extracts the files itself, thus you do not need to unblock the files of a package that you downloaded. The extension host removes a package from this cache when no load used it for 7 days.

## Start

When vatSys starts, the extension host:

1. Reads the `extensions.json` file of the profile (see [Profile manifest](#profile-manifest)).
2. Reads the `extension.json` file of each installed extension. It does not load an assembly yet.
3. Chooses one version of each extension, checks the dependencies, and finds the problems (see [Versions and dependencies](#versions-and-dependencies)).
4. Shows the problems in the vatSys error window.
5. Starts the chosen extensions that have no problem. Each extension starts after the extensions that it depends on.

## Versions and dependencies

You can install many versions of an extension. The extension host loads all of them, and enables the latest version that the profile allows. Only one version of an extension can be enabled at a time.

An extension can depend on other extensions (see the `dependencies` property of `extension.json`). The extension host:

- Chooses, for each dependency, the latest version that is in all the ranges that need it.
- Starts each extension after its dependencies, and stops it before them.
- Does not start an extension if a dependency is missing, has no version in the range, or cannot start. The other extensions start.
- Does not start the extensions in a dependency cycle, and shows the cycle (for example, `a → b → a`).

When you enable an extension in the Extension Manager, the extension host also enables its dependencies. When you disable an extension, the extension host also disables the extensions that depend on it, after you confirm.

## Profile manifest

A profile can contain an `extensions.json` file in its root directory. It tells the extension host which extensions the profile needs, allows, and does not allow:

```json
{
  "schemaVersion": "1.0.0",
  "allowUnlisted": true,
  "extensions": {
    "dev.eoinmotherway.tag-list": {
      "policy": "required",
      "version": "[1.2.0, 2.0.0)"
    },
    "dev.example.old-menus": {
      "policy": "disallowed",
      "reason": "It conflicts with Eurocat Menus."
    }
  }
}
```

| Property | Description |
|---|---|
| `schemaVersion` | The version of the manifest format, as a SemVer 2.0 version. The extension host reads the versions `1.x.x`. Use `1.0.0`. |
| `allowUnlisted` | If `false`, the profile allows only the extensions that it lists. The default is `true`. |
| `extensions` | The rules for each extension. The key is the ID of the extension. |
| `extensions.*.policy` | `required`, `optional` (the default), or `disallowed`. If no allowed version of a required extension is installed, the extension host shows an error in the vatSys error window. The extension host does not start a disallowed extension. |
| `extensions.*.version` | The versions that the profile allows, as a NuGet version range (for example, `[1.2.0, 2.0.0)`). The extension host enables the latest installed version in the range. The other versions cannot start. |
| `extensions.*.reason` | Why the profile does not allow the extension. The Extension Manager shows it. |
| `source` | An HTTPS URL. The extension host downloads the manifest from it, and uses it in place of the local manifest. |

### Remote manifest

To change the rules without a profile update, put the manifest on a web server, and put only the source in the profile:

```json
{
  "schemaVersion": "1.0.0",
  "source": "https://example.com/vatsys/extensions.json"
}
```

The extension host downloads the manifest each time vatSys starts, and keeps a copy in `%LOCALAPPDATA%\VatSysExtensions\ProfileManifests`. If the download fails, or if the downloaded manifest is not valid, the extension host uses the copy. A remote manifest cannot have a `source`.

## Extension Manager

Open the vatSys **Settings** menu, and click **Extension Manager**.

- Click **Add Extension**, and select a `.vsext` file or an `extension.json` file. The extension host loads the extension, but it does not enable it.
- Click an extension in the list to show its details, its controls, and its log on the right side.

The list shows the name, the version, and the state of each extension. A filled dot shows that the extension is enabled, a yellow dot shows that it is enabling or disabling, and a red dot shows that its last start failed. The log of the extension tells why. The state is **Cannot start** if the extension has a problem (for example, the profile does not allow it, its version is not in the range of the profile, or a dependency is missing). The extension host finds the problems again each time that you load or unload an extension.

Click **Actions** to open the actions of the selected extension:

- **Enable** or **Disable**: Starts or stops the extension, and its dependencies or the extensions that depend on it.
- **Reload**: Only for an enabled extension. Reads the `.vsext` file or the `extension.json` file again, and disables the old build and the extensions that depend on it. Then it puts the new build in the place of the old build, and enables the new build and those extensions again. To load a new build of a disabled extension, unload it and add it again.
- **Unload**: Disables the extension and the extensions that depend on it, and removes the extension from the list.
- **Open File Location**: Opens Explorer at the `.vsext` file of the extension, or at its directory if it is not a package.

After **Reload** or **Unload**, the old build stays in memory until vatSys closes.

The log keeps the newest 1000 entries of each extension. Select a level to show only the entries that have that level or a higher level. **Copy** copies the entries that show. **Clear** removes all the entries.

## Load a new build

The extension host does not lock the extension files. To try a change:

1. Build the extension.
2. Select the extension, and click **Reload**.

To compare a change with the old build, click **Add Extension**, and select the new build. Only one build of an extension can be enabled at a time. **Enable** is not available while another build of the extension is enabled.

## Messages from other plugins

The extension host has the mailbox `dev.eoinmotherway.extension-host` (see [VatSysExtensions.Messaging](../VatSysExtensions.Messaging)). It handles this message:

| Message type | Description |
|---|---|
| `dev.eoinmotherway.extension-host.open-extension-manager` | Opens the Extension Manager, or focuses it if it is open. The message has no data. |

The **Extensions** button of the [Eurocat Menus](../EurocatMenusExtension) sends this message.

# How the extension host works

This document gives the technical details of the extension host.
To install and use it, see the [README](../README.md).

## Extension packages

The extension host loads the extensions from these directories:

| Directory | The extension is for |
|---|---|
| `<profile>\Plugins` | Only that profile. |
| `<vatSys directory>\bin\Plugins` | All the profiles. |

An extension is a `.vsext` package.
The extension host searches the directories in the sequence of the table.
If two directories contain the same version of an extension, the extension host uses the first one.

A `.vsext` package is a zip file with `extension.json` at its root.
The extension host extracts each package to `%LOCALAPPDATA%\VatSysExtensions\Packages`.
It extracts the files itself, so you do not need to unblock the files of a package that you downloaded.
The extension host removes a package from this cache when no load used it for 7 days.

## Start

When vatSys starts, the extension host:

1. Reads the `extensions.json` file of the profile (see [Profile manifest](profile-manifest.md)).
2. Reads the `extension.json` file of each installed extension (it does not load the assemblies yet)
3. Chooses one version of each extension, checks the dependencies, and checks for problems (see [Versions and dependencies](#versions-and-dependencies)).
4. Shows any problems in the vatSys error window.
5. Starts the chosen extensions that have no problem, in the order that satisfies the dependencies.

## Versions and dependencies

You can install many versions of an extension.
The extension host loads all of them, and enables the latest version that the profile allows.
Only one version of an extension can be enabled at a time.

An extension can depend on other extensions (see the `dependencies` property of `extension.json`).
The extension host:

- Chooses, for each dependency, the latest version that is in all the ranges that need it.
- Starts each extension after its dependencies, and stops it before them.
- Does not start an extension if a dependency is missing, has no version in the range, or cannot start.
- Does not start the extensions in a dependency cycle, and shows the cycle (for example, `a → b → a`).

When you enable an extension in the Extension Manager, the extension host also enables its dependencies.
When you disable an extension, the extension host also disables the extensions that depend on it, after you confirm.

## Load a new build

The extension host does not lock the `.vsext` file.
To try a change:

1. Build the extension, and replace the `.vsext` file with the new package. The `InstallExtension` target of the [template](https://github.com/YuKitsune/VatSysExtensionTemplate) does this.
2. Select the extension, and click **Reload**.

To compare a change with the old build, click **Add Extension**, and select the new build. 
Only one build of an extension can be enabled at a time.
**Enable** is not available while another build of the extension is enabled.

## Messages from other plugins

The extension host has the mailbox `dev.eoinmotherway.extension-host` (see [VatSysExtensions.Messaging](../../VatSysExtensions.Messaging)).
It handles this message:

| Message type | Description |
|---|---|
| `dev.eoinmotherway.extension-host.open-extension-manager` | Opens the Extension Manager, or focuses it if it is open. The message has no data. |

The **Extensions** button of the [Eurocat Menus](../../EurocatMenusExtension) sends this message.

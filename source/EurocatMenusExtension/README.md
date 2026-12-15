# Eurocat Menus Extension

> [!NOTE]
> Even though the development of this plugin was inspired by real ATM systems such as those from Thales Group, the plugin is absolutely NOT affiliated with or endorsed by said company. The plugin and all associated files shall be used solely for the purpose of simulation on the VATSIM network.

## Extension and plugin

This example builds as a vatSys extension (`EurocatMenusExtension`) and as a normal vatSys plugin (`EurocatMenusPlugin`). Install only one of them.

- **Extension:** only the [vatSys Extension Host](../VatSysExtensionHost) can load it, and it can start and stop while vatSys runs. Put the build output (the directory with `extension.json`) or the `.vsext` package in `<profile>\Plugins`. The extension host starts the extension when vatSys starts. To start, stop, or reload it, open the Extension Manager from the vatSys **Settings** menu.
- **Plugin:** vatSys loads it when vatSys starts, without the extension host. Put the build output or the files from the zip file in `<profile>\Plugins`.

A plain build makes the extension. To make the plugin, build with `-p:BuildAsPlugin=true`. The `Plugin` class runs the extension as a plugin (see [VatSysExtensions.Hosting](../VatSysExtensions.Hosting/README.md#ship-an-extension-as-a-plugin)).

The `Install` build target installs the extension. With `--install-examples-as-plugins`, it installs the plugin.

When the extension stops, the vatSys menu bar shows again.

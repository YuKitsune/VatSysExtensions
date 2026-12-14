# Eurocat Menus Plugin

> [!NOTE]
> Even though the development of this plugin was inspired by real ATM systems such as those from Thales Group, the plugin is absolutely NOT affiliated with or endorsed by said company. The plugin and all associated files shall be used solely for the purpose of simulation on the VATSIM network.

## Extension

This plugin is a vatSys extension. Only the [vatSys Extension Host](https://github.com/YuKitsune/VatSysExtensions) can load it, and it can start and stop while vatSys runs. vatSys cannot load it.

To install it, put the build output (the directory with `extension.json`) or the `.vsext` package in `<profile>\Extensions`. The `Install` build target does this. The extension host starts the extension when vatSys starts. To start, stop, or reload it, open the Extension Manager from the vatSys **Tools** menu.

When the extension stops, the vatSys menu bar shows again.

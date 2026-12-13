# Eurocat Menus Plugin

> [!NOTE]
> Even though the development of this plugin was inspired by real ATM systems such as those from Thales Group, the plugin is absolutely NOT affiliated with or endorsed by said company. The plugin and all associated files shall be used solely for the purpose of simulation on the VATSIM network.

## Extension Host

Only the [vatSys Extension Host](../VatSysExtensionHost) can load this plugin. vatSys cannot load it. `Plugin` does the work. When the plugin stops, the vatSys menu bar shows again.

To use the plugin, open the Extension Manager, click **Add Plugin**, select the plugin assembly, and click **Start**.

The `Install` build target puts the plugin in `Profile\Extensions`, and not in `Profile\Plugins`, so that vatSys does not lock its files.

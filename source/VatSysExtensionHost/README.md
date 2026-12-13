# vatSys Extension Host

A vatSys plugin that loads the extensions, and starts and stops them while vatSys runs.

See [Hosting](../../README.md#hosting) to make an extension that the extension host can load.

## Use

Open the vatSys **Tools** menu, and click **Extension Manager**.

- Click **Add Extension**, and select the extension assembly (`.dll`). The extension host loads the extension, but it does not enable it. The dependencies must be in the same directory as the extension assembly.
- Click an extension in the list to show its details, its controls, and its log on the right side.

The list shows the name, the version, and the state of each extension. A filled dot shows that the extension is enabled. A red dot shows that the last start failed. The version is the text in `version.txt` beside the extension assembly. If there is no `version.txt`, the version is the file version of the assembly.

The controls of the selected extension are:

- **Enable** or **Disable**: Starts or stops the extension.
- **Reload**: Loads the extension file again, and puts the new build in the place of the old build. If the old build is enabled, the extension host disables it, and then enables the new build.
- **Unload**: Disables the extension, and removes it from the list.

After **Reload** or **Unload**, the old build stays in memory until vatSys closes.

The log keeps the newest 1000 entries of each extension. Select a level to show only the entries that have that level or a higher level. **Copy** copies the entries that show. **Clear** removes all the entries.

## Load a new build

The extension host does not lock the extension files. To try a change:

1. Build the extension.
2. Select the extension, and click **Reload**.

To compare a change with the old build, click **Add Extension**, and select the new build. You can load many builds of an extension with the same ID, but only one of them can be enabled at a time. The **Enable** button is disabled while another build of the extension is enabled.

# vatSys Extension Host

A vatSys plugin for loading and managing extensions.

> [!TIP]
> **Looking for the SDK to make extensions?**
> See [VatSysExtensions.Hosting](../VatSysExtensions.Hosting/README.md).
> It shows how to write an extension that the Extension Host can load, and how to ship it as a plugin too.

<img src="./screenshot.png" align="center" />

## Install the extension host

Make sure that you have [vatSys](https://virtualairtrafficsystem.com/) version 1.4.20 or later, and .NET Framework 4.7.2 or later.

1. Download `VatSysExtensionHost.<version>.zip` from the [latest release on GitHub](https://github.com/YuKitsune/VatSysExtensions/releases/latest).
2. Extract the files into your vatSys plugins directory:
   ```
   Documents\vatSys Files\Profiles\<Profile Name>\Plugins\VatSysExtensionHost
   ```
   To install the extension host for all the profiles, extract the files into `<vatSys directory>\bin\Plugins\VatSysExtensionHost` (usually in Program Files).
3. Run `unblock-dlls.bat` (included in the zip) to unblock the DLL files. Windows blocks the files that you download, and vatSys cannot load a blocked DLL file.
4. Open vatSys, and make sure that **Extension Manager** shows in the **Settings** menu.

If **Extension Manager** does not show in the **Settings** menu, the DLL files are probably blocked.
Close vatSys, make sure that `unblock-dlls.bat` is in the same directory as the DLL files, run it again, and then open vatSys.

## Install an extension

An extension is a `.vsext` file.

1. Download the `.vsext` file of the extension.
2. Put it in the `Plugins` directory of your profile:
   ```
   Documents\vatSys Files\Profiles\<Profile Name>\Plugins
   ```
   To install the extension for all the profiles, put it in `<vatSys directory>\bin\Plugins`.
3. Open vatSys.

The extension host loads the extension automatically.
You do not need to extract the `.vsext` file, or unblock it.

To delete an extension, close vatSys, and delete its `.vsext` file.

Extensions can be managed while vatSys is running via the Extension Manager, located in **Settings** → **Extension Manager**.

## More information

- [Configure the extensions of a profile](docs/profile-manifest.md): For profile maintainers. Configure which extensions are required, allowed, disallowed, and which versions are allowed.
- [How the extension host works](docs/how-it-works.md): Technical details about packages, versions, and dependencies.

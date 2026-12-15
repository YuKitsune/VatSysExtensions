<h1 align="center">
  vatSys Extensions
</h1>

<h3 align="center">
  Libraries that make it easier to develop vatSys plugins, and plugins that start and stop while vatSys runs.

  [![GitHub Workflow Status](https://img.shields.io/github/actions/workflow/status/yukitsune/vatSysToolbox/build.yml?branch=main)](https://github.com/YuKitsune/vatSysToolbox/actions/workflows/build.yml)
  [![License](https://img.shields.io/github/license/YuKitsune/vatSysToolbox)](https://github.com/YuKitsune/vatSysToolbox/blob/main/LICENSE)
  [![Latest Release](https://img.shields.io/github/v/release/YuKitsune/vatSysToolbox?include_prereleases)](https://github.com/YuKitsune/vatSysToolbox/releases)
  [![built with Fallout](https://img.shields.io/badge/built%20with-Fallout-F5C800?logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCI%2BPGNpcmNsZSBjeD0iMTIiIGN5PSIxMiIgcj0iMTIiIGZpbGw9IiNGNUM4MDAiLz48ZyBmaWxsPSIjMTExIj48Y2lyY2xlIGN4PSIxMiIgY3k9IjEyIiByPSIzLjEiLz48cGF0aCBkPSJNOS45OSA5LjAyQTMuNiAzLjYgMCAwIDEgMTQuMDEgOS4wMkwxOC40OSAyLjM4QTExLjYgMTEuNiAwIDAgMCA1LjUxIDIuMzhaTTE1LjU5IDExLjc1QTMuNiAzLjYgMCAwIDEgMTMuNTggMTUuMjRMMTcuMDkgMjIuNDNBMTEuNiAxMS42IDAgMCAwIDIzLjU3IDExLjE5Wk0xMC40MiAxNS4yNEEzLjYgMy42IDAgMCAxIDguNDEgMTEuNzVMMC40MyAxMS4xOUExMS42IDExLjYgMCAwIDAgNi45MSAyMi40M1oiLz48L2c%2BPC9zdmc%2B)](https://github.com/Fallout-build/Fallout)
</h3>

## Overview

vatSys Extensions contains the code that many vatSys plugins need, and the vatSys Extension Host, which starts and stops plugins while vatSys runs. It is a set of packages. Use only the packages that you need. Each project has a README with the details and the API.

### Packages

| Package | Description | Depends on |
|---|---|---|
| [`VatSysExtensions.Core`](source/VatSysExtensions.Core) | The error window, the time provider, background work, and configuration files. | — |
| [`VatSysExtensions.Wpf`](source/VatSysExtensions.Wpf) | WPF views in vatSys windows, the vatSys styles and controls, DPI awareness, and the UI thread. | `.Core` |
| [`VatSysExtensions.Messaging`](source/VatSysExtensions.Messaging) | Messages, requests, and broadcasts between the plugins in the same vatSys process. | `.Core` |
| [`VatSysExtensions.Messaging.MediatR`](source/VatSysExtensions.Messaging.MediatR) | Handles the messages from other plugins with MediatR. | `.Messaging` |
| [`VatSysExtensions.Hosting`](source/VatSysExtensions.Hosting) | Makes extensions: plugins that the vatSys Extension Host starts and stops while vatSys runs. | — |
| [`VatSysExtensions.Fallout`](source/VatSysExtensions.Fallout) | [Fallout](https://github.com/Fallout-build/Fallout) build tasks that package and install an extension. | — |

No package needs `VatSysExtensions.Hosting`. You can use the other packages in a normal `IPlugin` plugin.

### Plugins and examples

| Project | Description |
|---|---|
| [vatSys Extension Host](source/VatSysExtensionHost) | The vatSys plugin that loads the extensions, and the Extension Manager window. |
| [Tag List](source/TagListExtension) | An example extension that shows the quick tags in a list. |
| [Eurocat Menus](source/EurocatMenusExtension) | An example extension that replaces the vatSys menu bar with the Eurocat menus. |

## Installation

The packages are available from nuget.org. Add the packages that you need to your project. For example:

```shell
dotnet add package VatSysExtensions.Wpf
```

The packages target .NET Framework 4.7.2. `VatSysExtensions.Core` and `VatSysExtensions.Wpf` reference `vatSys.exe`. Set the `VatSysPath` MSBuild property to the vatSys installation directory if vatSys is not installed in the default location.

> [!IMPORTANT]
> Merge the packages into your plugin assembly (for example, with ILRepack). Other plugins can use different versions of the packages. If you do not merge the packages, vatSys can load the incorrect version.

## Building

Run the build script from the root of the repository:

```shell
./build.sh Compile
```

The build downloads vatSys if you do not set the `VatSysPath` parameter.

To install the extension host and the example extensions to a profile (`<profile>\Plugins`):

```shell
./build.sh Install --profile-name "My Profile"
```

Without `--profile-name`, the build installs them to the vatSys plugins directory for all the profiles (`<vatSys directory>\bin\Plugins`). The vatSys directory is usually in Program Files, thus run the build as an administrator. The build finds vatSys from the registry. To use a different vatSys, set the `VatSysPath` parameter to the path of `vatSys.exe`.

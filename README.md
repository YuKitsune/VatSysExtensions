<h1 align="center">
  vatSys Extensions
</h1>

<h3 align="center">
  A suite of libraries for developing vatSys plugins and extensions.

  [![GitHub Workflow Status](https://img.shields.io/github/actions/workflow/status/yukitsune/vatSysToolbox/build.yml?branch=main)](https://github.com/YuKitsune/vatSysToolbox/actions/workflows/build.yml)
  [![License](https://img.shields.io/github/license/YuKitsune/vatSysToolbox)](https://github.com/YuKitsune/vatSysToolbox/blob/main/LICENSE)
  [![Latest Release](https://img.shields.io/github/v/release/YuKitsune/vatSysToolbox?include_prereleases)](https://github.com/YuKitsune/vatSysToolbox/releases)
  [![NuGet](https://img.shields.io/nuget/v/VatSysExtensions.Core)](https://www.nuget.org/packages?q=VatSysExtensions)
  [![built with Fallout](https://img.shields.io/badge/built%20with-Fallout-F5C800?logo=data%3Aimage%2Fsvg%2Bxml%3Bbase64%2CPHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNCAyNCI%2BPGNpcmNsZSBjeD0iMTIiIGN5PSIxMiIgcj0iMTIiIGZpbGw9IiNGNUM4MDAiLz48ZyBmaWxsPSIjMTExIj48Y2lyY2xlIGN4PSIxMiIgY3k9IjEyIiByPSIzLjEiLz48cGF0aCBkPSJNOS45OSA5LjAyQTMuNiAzLjYgMCAwIDEgMTQuMDEgOS4wMkwxOC40OSAyLjM4QTExLjYgMTEuNiAwIDAgMCA1LjUxIDIuMzhaTTE1LjU5IDExLjc1QTMuNiAzLjYgMCAwIDEgMTMuNTggMTUuMjRMMTcuMDkgMjIuNDNBMTEuNiAxMS42IDAgMCAwIDIzLjU3IDExLjE5Wk0xMC40MiAxNS4yNEEzLjYgMy42IDAgMCAxIDguNDEgMTEuNzVMMC40MyAxMS4xOUExMS42IDExLjYgMCAwIDAgNi45MSAyMi40M1oiLz48L2c%2BPC9zdmc%2B)](https://github.com/Fallout-build/Fallout)
</h3>

> [!IMPORTANT]
> **Looking for the vatSys Extension Host?** If you want to install and use extensions in vatSys, you only need the Extension Host.
>
> - [Download the latest version](https://github.com/YuKitsune/VatSysExtensions/releases/latest): the `VatSysExtensionHost.<version>.zip` file.
> - [Read how to install and use it](source/VatSysExtensionHost/README.md).

## Packages

| Package | Description |
|---|---|
| [`VatSysExtensions.Core`](source/VatSysExtensions.Core) | A basic set of helpers and abstractions. |
| [`VatSysExtensions.Wpf`](source/VatSysExtensions.Wpf) | Support for WPF views in vatSys windows. |
| [`VatSysExtensions.Messaging`](source/VatSysExtensions.Messaging) | Inter-plugin messaging. |
| [`VatSysExtensions.Messaging.MediatR`](source/VatSysExtensions.Messaging.MediatR) | MediatR support for inter-plugin messaging. |
| [`VatSysExtensions.Alerts`](source/VatSysExtensions.Alerts) | Custom alerts, shown in the labels and the strips with the alerts of vatSys. |
| [`VatSysExtensions.Hosting`](source/VatSysExtensions.Hosting) | SDK for creating [vatSys Extensions](source/VatSysExtensions.Hosting/README.md#what-is-an-extension). |
| [`VatSysExtensions.Fallout`](source/VatSysExtensions.Fallout) | [Fallout](https://github.com/Fallout-build/Fallout) build tasks for packaging and installing extensions. |

## Plugins and examples

| Project | Description |
|---|---|
| [vatSys Extension Host](source/VatSysExtensionHost) | The vatSys plugin that loads extensions. |
| [Tag List](source/TagListExtension) | An example extension that shows quick tags in a list. |
| [Eurocat Menus](source/EurocatMenusExtension) | An example extension that replaces the vatSys menu bar with a Eurocat-like menu. |
| [ETO Alert](source/EtoAlertExtension) | An example extension that raises an alert when a pilot estimate differs from the estimate of vatSys. |

## Installation

The packages are available from nuget.org.
Add the packages that you need to your project.

```shell
dotnet add package VatSysExtensions.Wpf
```

The packages target .NET Framework 4.7.2. `VatSysExtensions.Core`, `VatSysExtensions.Wpf`, and `VatSysExtensions.Alerts` reference `vatSys.exe`.
Set the `VatSysExePath` MSBuild property to the path of `vatSys.exe` if vatSys is not installed in the default location.

> [!IMPORTANT]
> Merge the packages into your plugin assembly (for example, with ILRepack).
> Other extensions can use different versions of the packages.
> If you do not merge the packages, vatSys can load the incorrect version.

## Building

Run the build script from the root of the repository:

```shell
./build.sh Compile
```

The build downloads vatSys if it is not installed.

To install the extension host and the example extensions to a profile (`<profile>\Plugins`):

```shell
./build.sh Install --profile-name "My Profile"
```

The examples build as extensions and as plugins.
`Install` installs them as extensions.
To install the plugins instead, add `--install-examples-as-plugins` to the install command.

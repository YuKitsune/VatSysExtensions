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

vatSys Extensions contains the code that many vatSys plugins need. It is a set of packages. Use only the packages that you need: no package needs the others, except as the table shows.

| Package | Features | Depends on |
|---|---|---|
| `VatSysExtensions.Core` | [Error window](#error-window), [clock](#clock), [background work](#background-work), and [configuration](#configuration). | — |
| `VatSysExtensions.Wpf` | [Windows](#windows), [styles and controls](#styles-and-controls), and [DPI awareness](#dpi-awareness). | `.Core` |
| `VatSysExtensions.Messaging` | [Messages between plugins](#messages-between-plugins) in the same vatSys process. | `.Core` |
| `VatSysExtensions.Messaging.MediatR` | Handle the messages from other plugins with [MediatR](#mediatr). | `.Messaging` |
| `VatSysExtensions.Hosting` | [Extensions](#extensions): plugins that the vatSys Extension Host starts and stops while vatSys runs. | — |
| `VatSysExtensions.Fallout` | [Fallout](https://github.com/Fallout-build/Fallout) build tasks that package and install an extension. See [the package](source/VatSysExtensions.Fallout). | — |

The repository also contains the [vatSys Extension Host](source/VatSysExtensionHost), the vatSys plugin that loads the extensions, and two example extensions: the [Tag List](source/TagListPlugin) and the [Eurocat Menus](source/EurocatMenusPlugin).

## Installation

The packages are available from nuget.org. Add the packages that you need to your plugin project. For example:

```shell
dotnet add package VatSysExtensions.Wpf
```

The packages target .NET Framework 4.7.2. `VatSysExtensions.Core` and `VatSysExtensions.Wpf` reference `vatSys.exe`. Set the `VatSysPath` MSBuild property to the vatSys installation directory if vatSys is not installed in the default location.

> [!IMPORTANT]
> Merge the packages into your plugin assembly (for example, with ILRepack). Other plugins can use different versions of the packages. If you do not merge the packages, vatSys can load the incorrect version.

## Service collection

Register the features that your plugin uses in a `ServiceCollection` from `Microsoft.Extensions.DependencyInjection`. Each feature has an extension method, and you can chain the calls. You must also register the logging services.

```csharp
var services = new ServiceCollection()
    .AddLogging()
    .AddErrorWindow("My Plugin")                  // VatSysExtensions.Core. The name that shows with the errors.
    .AddClock()                                   // VatSysExtensions.Core
    .AddWindowManager()                           // VatSysExtensions.Wpf
    .AddWorkQueue()                               // VatSysExtensions.Core
    .AddPluginMessenger("dev.example.my-plugin"); // VatSysExtensions.Messaging. The mailbox name of your plugin.
```

If you do not register an error window, the other features do not show their errors to the user.

## Features

In the larger features, **Usage** tells you how to use the feature, and **Notes** has the details that you need only sometimes.

### Error window

Package: `VatSysExtensions.Core`

`IErrorWindow` shows errors to the user in the vatSys error window. The error window shows each message one time each minute at most. It does not write to the log. Use a logger for the information that the developers need.

```csharp
errorWindow.Show($"Could not load the configuration: {exception.Message}");
```

### Clock

Package: `VatSysExtensions.Core`

`IClock` gives the current time in UTC. Use a fake clock in tests.

### Windows

Package: `VatSysExtensions.Wpf`

Use `WindowManager` to open a WPF view in a vatSys window. Each is identified by a key.

```csharp
windowManager.OpenOrFocus(
    key: "my-plugin.settings",
    title: "Settings",
    createView: windowHandle => new SettingsView(new SettingsViewModel(windowHandle)),
    new WindowOptions { Size = WindowSize.Absolute(400, 300), CanMinimise = false });
```

- `Open` opens the window.
- `OpenOrFocus` opens the window, or focuses it if it is already open.
- `Toggle` opens the window, or closes it if it is already open. If the window is minimised, `Toggle` focuses it.
- `IsOpen` tells you if the window is open.
- `Focus` focuses the window if it is open. It returns `false` if the window is not open.
- `Close` closes the window.

`WindowOptions` sets these options of the window:

- `Size`: `WindowSize.Content` (the default) gives the window the size of the view, and the user cannot change it. `WindowSize.Absolute(width, height)` gives the window a size that the user can change.
- `CanClose`, `CanMinimise`, and `CanSendToBack` show or hide the close, minimise, and send-to-back buttons.
- `MiddleClickToClose`: a middle-click on the window background closes the window. The default is `false`.
- `MinimumSize` and `MaximumSize` set the limits of the size that the user can give the window. Use them only with `WindowSize.Absolute`.

The view receives an `IWindowHandle`. Give it to the view model, so that the view model can control its window:

- `Focus` and `Close` focus and close the window.
- `Shown` occurs when the window shows for the first time. WPF controls in the window can get the keyboard focus only after this event.
- `Moved` occurs when the window moves.
- `BeforeClose` occurs when the window is about to close. Set `Cancel` to `true` to keep the window open. Some closes cannot be cancelled (for example, when vatSys closes).

Use `ShowPopup` to show a WPF view in a small popup at the mouse cursor. You can provide an offset using `PopupOptions`. The popup has no border or title bar, and it closes when the user clicks outside it. Use the `IWindowHandle` to close the popup from the view or the view model.

```csharp
windowManager.ShowPopup(windowHandle => new MyPopupView(new MyPopupViewModel(windowHandle)));
```

When the window closes, it disposes the view model (the `DataContext` of the view) if the view model is `IDisposable` or `IAsyncDisposable`.

### Styles and controls

Package: `VatSysExtensions.Wpf`

Add the styles to the resources of your view:

```xml
<UserControl xmlns:toolbox="clr-namespace:VatSysExtensions;assembly=VatSysExtensions.Wpf"
             xmlns:controls="clr-namespace:VatSysExtensions.Controls;assembly=VatSysExtensions.Wpf">
    <UserControl.Resources>
        <ResourceDictionary Source="/VatSysExtensions.Wpf;component/Styles.xaml" />
    </UserControl.Resources>
</UserControl>
```

Use the `VatSysColour` markup extension to get a colour from the vatSys profile:

```xml
<TextBlock Foreground="{toolbox:VatSysColour InteractiveText}" />
```

`VatSysFont` gives the font of the vatSys windows. `Bevel` gives the brushes and the sizes of the vatSys bevels.

Most controls get the vatSys style automatically. Text, borders, and scroll viewers need a style key.

```xml
<!-- Text. Use GenericTextStyle for window text, and InteractiveTextStyle for text on controls that the user can use. -->
<TextBlock Style="{StaticResource GenericTextStyle}" Text="Display Levels" />
<TextBlock Style="{StaticResource InteractiveTextStyle}" Text="Main SCM" />

<!-- Buttons -->
<Button Content="Enter" />
<ToggleButton Content="Show" />

<!-- Borders. Also SunkenBorderStyle and OutlineBorderStyle. -->
<!-- The style sets controls:Bevel.BorderType (Raised, Sunken, or Outline), which draws the bevel as the BorderBrush. -->
<Border Style="{StaticResource RaisedBorderStyle}" Background="{toolbox:VatSysColour WindowBackground}" Padding="4">
    <TextBlock Style="{StaticResource GenericTextStyle}" Text="Raised" />
</Border>

<!-- Separators. Also RaisedSeparatorStyle. -->
<!-- In a horizontal StackPanel, the line is vertical. In other panels, controls:Bevel.Orientation sets the direction. -->
<Separator controls:Bevel.Orientation="Vertical" />

<!-- Text boxes -->
<!-- controls:CursorCapture.IsEnabled keeps the mouse cursor in the text box while it has the keyboard focus. -->
<TextBox MaxLength="4" controls:CursorCapture.IsEnabled="True" />
<PasswordBox />

<!-- Check boxes and radio buttons -->
<CheckBox Content="Main SCM" IsChecked="{Binding ShowMainScm}" />
<RadioButton GroupName="LabelFont" Content="Small" />
<RadioButton GroupName="LabelFont" Content="Large" />

<!-- Sliders. The value shows above the thumb. -->
<Slider Minimum="0" Maximum="5" TickFrequency="1" IsSnapToTickEnabled="True" Value="{Binding Brightness}" />

<!-- Combo boxes -->
<ComboBox ItemsSource="{Binding Runways}" SelectedItem="{Binding SelectedRunway}" />

<!-- Lists, with the vatSys scroll bar -->
<ListBox ItemsSource="{Binding Flights}" />

<!-- Scroll viewers, with the vatSys scroll bar -->
<ScrollViewer Style="{StaticResource CustomScrollViewerStyle}">
    <ItemsControl ItemsSource="{Binding Strips}" />
</ScrollViewer>

<!-- Context menus -->
<TextBlock Text="Right-click">
    <TextBlock.ContextMenu>
        <ContextMenu>
            <MenuItem Header="Delete" />
        </ContextMenu>
    </TextBlock.ContextMenu>
</TextBlock>

<!-- Arrows -->
<controls:Arrow Direction="Right" Foreground="{toolbox:VatSysColour WindowBackground}" />
```

### Background work

Package: `VatSysExtensions.Core`

`WorkQueue` does work items one at a time, in the sequence that they were added. Work items that change the same state do not need a lock if they use the same queue.

```csharp
workQueue.Enqueue(async () => await UpdateSequence());
```

`BackgroundTask` runs a long-running worker that you can start and stop. Make one for each worker.

### Messages between plugins

Package: `VatSysExtensions.Messaging`

`IPluginMessenger` sends messages to other plugins in the same vatSys process. The messages stay in memory.

- `SendAsync` sends a message to one plugin.
- `BroadcastAsync` sends a message to all the other plugins.
- `RequestAsync` sends a request to one plugin, and waits for the reply.
- `Send` and `Broadcast` send a message, but do not wait for the recipient to handle it. If the message cannot be sent, they throw an exception.

The content of a message is optional. If you do not give content, the message has an empty payload and an empty content type.

Each plugin has an inbound queue. If the recipient is not ready, the message stays in its queue until the recipient calls `Start`. Add your handlers before you call `Start`.

```csharp
var json = new JsonMessageSerializer();

messenger.Subscribe("dev.example.my-plugin.sequence-updated", (message, cancellationToken) =>
{
    var sequence = message.Deserialize<Sequence>(json);
    return Task.CompletedTask;
});

messenger.Handle("dev.example.my-plugin.get-sequence", (request, cancellationToken) =>
    Task.FromResult(json.ToContent(GetSequence())));

messenger.Start();

await messenger.BroadcastAsync("dev.example.my-plugin.sequence-updated", sequence, json);
var reply = await messenger.RequestAsync("OtherPlugin", "dev.example.other-plugin.get-status", query, json);
```

Other plugins use the mailbox name of your plugin to send messages to it. Use a reverse DNS name for the mailbox name.

Use a reverse domain name as the prefix of each message type (for example, `dev.example.my-plugin.sequence-updated`). This prevents conflicts between plugins.

The message data is bytes. Each message has a content type, so plugins can use different formats. VatSysExtensions.Messaging contains `JsonMessageSerializer`. To use a different format (for example, MessagePack), implement `IMessageSerializer`. If a handler accepts more than one format, give all the serializers to `Deserialize`:

```csharp
var sequence = message.Deserialize<Sequence>(json, messagePack);
```

If a plugin receives a direct message or a request that it has no handler for, it logs a warning. The sender of a direct message is not told. The requester of a request receives a `MessagingException`, so that it does not wait forever.

#### Messages inside a plugin

Use `IPluginMessenger` only for messages that go to other plugins, or come from other plugins.
For messages between the components in your plugin (for example, from a view model to the plugin class), use a different messenger.

```mermaid
flowchart LR
    subgraph vatSys["vatSys process"]
        subgraph MyPlugin["My plugin"]
            ViewModel["View model"]
            Service["Service"]
            PluginClass["Plugin class"]
            Internal{{"Internal messenger"}}
            Messenger{{"IPluginMessenger"}}

            ViewModel <--> Internal
            Service <--> Internal
            PluginClass <--> Internal
            PluginClass <--> Messenger
        end

        Transport(["Message transport"])
        OtherPlugin["Other plugin"]

        Messenger <--> Transport
        Transport <--> OtherPlugin
    end
```

The two kinds of messages have different properties:

| | `IPluginMessenger` | Internal messenger |
|---|---|---|
| Recipients | Other plugins | Components in the same plugin |
| Data | Bytes, with a content type. You must serialize the data. | .NET objects. |
| Delivery | The message goes into a queue. A background thread handles it later. | The messenger usually calls the handlers immediately, on the same thread. |
| Contract | The message type and the payload are a public contract. Other plugins can depend on them. | You can change the messages at any time. |

VatSysExtensions.Messaging does not contain an internal messenger. Use the messenger that you prefer. We recommend `WeakReferenceMessenger` from the [CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/messenger) package. You can also use MediatR notifications, or .NET events.

```csharp
// A message inside the plugin
public record WindowOpenedMessage;

// The view model sends the message
WeakReferenceMessenger.Default.Send(new WindowOpenedMessage());

// The plugin class receives the message, and tells the other plugins
WeakReferenceMessenger.Default.Register<Plugin, WindowOpenedMessage>(this, (plugin, _) =>
    plugin._messenger.Broadcast("dev.example.my-plugin.window-opened"));
```

The [Tag List plugin](source/TagListPlugin) uses this pattern.

### Configuration

Package: `VatSysExtensions.Core`

`ConfigurationLocator` finds a configuration file. It searches these directories in this sequence:

1. `Profile\Plugins\Configs\<Plugin Name>`
2. `Profile\Plugins\Configs`
3. `Profile\Plugins`
4. `Profile`
5. The directory of the plugin assembly

```csharp
var configurationFilePath = ConfigurationLocator.LocateConfigurationFile(this, "MyPlugin.json");
```

### DPI awareness

Package: `VatSysExtensions.Wpf`

WPF content in vatSys has the correct scale only if Windows runs vatSys as a DPI-unaware application. Call `DpiAwareness.EnsureDpiAwareness()` when your plugin starts. This method sets the Windows compatibility setting for `vatSys.exe`. If the setting changes, the method restarts vatSys.

## Extensions

Package: `VatSysExtensions.Hosting`

vatSys loads its plugins only at startup, and it cannot unload them. An **extension** is a plugin that the [vatSys Extension Host](source/VatSysExtensionHost) loads, starts, and stops while vatSys runs. You can enable, disable, and reload an extension without a restart of vatSys. The other packages do not need extensions: you can use them in a normal `IPlugin` plugin.

To use extensions, install the extension host (see [its README](source/VatSysExtensionHost)), and put each extension in a vatSys plugin directory: `<profile>\Plugins` or `<vatSys directory>\bin\Plugins`.

#### The extension class

Implement `IExtension`. The class must have a public constructor that has no parameters. The extension assembly must have exactly one class that implements `IExtension`.

```csharp
public class MyExtension : IExtension
{
    public void ConfigureExtension(IServiceCollection services)
    {
        // Add the services of the extension
    }

    public Task StartAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken) { ... }

    public Task StopAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken) { ... }
}
```

Each start uses a new instance of the class and a new service collection. The service collection already contains:

- The logging services. The logs show in the Extension Manager.
- `ExtensionContext`, which gives the extension ID and the path of the extension assembly.

The extension host calls `ConfigureExtension`, then `StartAsync`, and then `StopAsync`. After the stop, it disposes the service provider. It calls all the methods on the UI thread.

`StopAsync` must undo all that `StartAsync` did. For example, close the windows, remove the menu items, remove the Harmony patches, and unsubscribe from the static events (such as `MMI.SelectedTrackChanged` and `Application.Idle`). If it does not, the old build continues to run at the same time as the new build.

#### The manifest

Add an `extension.json` file (the manifest) to the extension project:

```json
{
  "schemaVersion": 1,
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

When the project builds, the `VatSysExtensions.Hosting` package copies `extension.json` to the output directory. The manifest is the only place that has the version of the extension. The build does not set a version on the assembly. When you package the extension, the `Pack` task of the [`VatSysExtensions.Fallout`](source/VatSysExtensions.Fallout) package sets the version in the manifest of the package.

| Property | Required | Description |
|---|---|---|
| `schemaVersion` | Yes | The version of the manifest format. It must be `1`. |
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

#### Packaging

An extension is a directory that contains `extension.json` and the extension files, or a `.vsext` package. A `.vsext` package is a zip file of that directory, with `extension.json` at its root.

Put the dependencies of the extension in the same directory as the extension assembly. The extension host loads them from that directory, and other extensions can use different versions of the same dependencies. You can also merge the dependencies into the extension assembly (for example, with ILRepack). If you merge them, keep Harmony (`0Harmony.dll`) as a separate file.

The [`VatSysExtensions.Fallout`](source/VatSysExtensions.Fallout) package has build tasks that make the `.vsext` package, and install the extension to a profile.

#### Notes

- .NET Framework cannot unload an assembly. The extension host loads the assemblies from bytes, so that the files are not locked. The assemblies stay in memory until vatSys closes. Thus, each load uses more memory.
- An assembly that is loaded from bytes has no location. Use `ExtensionContext.AssemblyPath`, and not `Assembly.Location`.
- The extension host finds the types by their full names. Do not rename the VatSysExtensions.Hosting namespace when you merge VatSysExtensions.Hosting into your extension.
- When vatSys closes, the extension host calls `StopAsync`, but it does not wait for it.

## Integrations

### MediatR

The `VatSysExtensions.Messaging.MediatR` package sends the messages and the requests from other plugins to MediatR handlers. Add the package to your plugin project:

```shell
dotnet add package VatSysExtensions.Messaging.MediatR
```

The package uses MediatR 12. Merge MediatR into your plugin assembly too.

Connect each message type to a notification or a request:

```csharp
var json = new JsonMessageSerializer();

// All the INotificationHandler<SequenceUpdatedNotification> handlers receive each message
messenger.SubscribeNotification<SequenceUpdatedNotification>("dev.example.other-plugin.sequence-updated", mediator, json);

// The IRequestHandler<GetSequenceRequest, Sequence> handler gives the reply to each request
messenger.HandleRequest<GetSequenceRequest, Sequence>("dev.example.my-plugin.get-sequence", mediator, json);

messenger.Start();
```

You can also put the message type on the handler with an attribute, and connect all the handlers in an assembly:

```csharp
[PluginMessageHandler("dev.example.other-plugin.sequence-updated")]
public class SequenceUpdatedHandler : INotificationHandler<SequenceUpdatedNotification>
{
    public Task Handle(SequenceUpdatedNotification notification, CancellationToken cancellationToken) { ... }
}

[PluginMessageHandler("dev.example.my-plugin.get-sequence")]
public class GetSequenceHandler : IRequestHandler<GetSequenceRequest, Sequence>
{
    public Task<Sequence> Handle(GetSequenceRequest request, CancellationToken cancellationToken) { ... }
}

messenger.SubscribeHandlers(typeof(Plugin).Assembly, mediator, json);
messenger.Start();
```

MediatR publishes a notification to all the handlers of its class. Thus, all the handlers of the notification receive the messages, also the handlers that do not have the attribute.

The serializer converts the payload to the notification or the request, and the response to the reply. The handlers run on the thread of the messenger. Use `IGuiInvoker` to change the UI from a handler (see [The UI thread](#the-ui-thread)).

## The UI thread

vatSys and all the plugins use one UI thread. `IGuiInvoker` does an action on that thread. Do not use `IGuiInvoker` unless you must.

You must use `IGuiInvoker` only if both of these conditions are true:

1. The code can run on a thread that is not the UI thread. For example:
   - `OnFDRUpdate` and `OnRadarTrackUpdate`
   - The `Network` events
   - The plugin messenger handlers and the MediatR handlers
   - `WorkQueue`, `Task.Run`, `System.Timers.Timer`, and code after `ConfigureAwait(false)`
   - Some vatSys events, for example `MMI.SelectedTrackChanged`. These can occur on any thread.
2. The code changes something that must change on the UI thread:
   - A WinForms form or control, or a WPF element. For example, it makes, shows, or closes a window.
   - The state that a WPF view binds to. For example, a view model property or collection.
   - A vatSys menu item, or something that is only for the UI thread, such as a message filter.

Do not use `IGuiInvoker` in these cases:

- **The code always runs on the UI thread.** For example: WinForms and WPF event handlers, menu item clicks, form events, `Application.Idle`, and a `DispatcherTimer`. On the UI thread the action runs immediately, so the call does nothing. Call the code directly, and catch the exceptions, because an exception that is not caught on the UI thread stops vatSys.
- **The code does not change the UI.** For example, it reads or changes plugin data, or it sends a message.
- **A method that you call already goes to the UI thread.** For example, `WindowManager` opens and closes windows on the UI thread.
- **The UI does not change.** Do the checks on the background thread first. For example, if a window shows one aircraft, do not post the updates of the other aircraft.

From a thread that is not the UI thread, each call posts one message to the UI thread. A thread can have a maximum of 10,000 posted messages. If the queue becomes full, the WPF content in vatSys can stop until vatSys restarts. Thus, do not call `IGuiInvoker` for each radar track update or each flight plan update.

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

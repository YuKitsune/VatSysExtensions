# vatSys Extensions WPF

Support for WPF views in vatSys windows, with the styles, the colours, and the fonts of the vatSys profile.

```shell
dotnet add package VatSysExtensions.Wpf
```

The package uses `VatSysExtensions.Core`. Register the window manager with `AddWindowManager`:

```csharp
var services = new ServiceCollection()
    .AddLogging()
    .AddErrorWindow("My Plugin")
    .AddWindowManager();
```

## Windows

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
- `CloseAll` closes all the windows that the window manager opened. Call it when an extension stops.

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

## Styles and controls

Add the styles to the resources of your view:

```xml
<UserControl xmlns:extensions="clr-namespace:VatSysExtensions;assembly=VatSysExtensions.Wpf"
             xmlns:controls="clr-namespace:VatSysExtensions.Controls;assembly=VatSysExtensions.Wpf">
    <UserControl.Resources>
        <ResourceDictionary Source="/VatSysExtensions.Wpf;component/Styles.xaml" />
    </UserControl.Resources>
</UserControl>
```

Use the `VatSysColour` markup extension to get a colour from the vatSys profile:

```xml
<TextBlock Foreground="{extensions:VatSysColour InteractiveText}" />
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

<!-- Borders. Also SunkenBorderStyle, OutlineBorderStyle (a groove), and FrameBorderStyle (raised outside, sunken inside). -->
<!-- The style sets controls:Bevel.BorderType (Raised, Sunken, Outline, or Frame), which draws the bevel as the BorderBrush. -->
<Border Style="{StaticResource RaisedBorderStyle}" Background="{extensions:VatSysColour WindowBackground}" Padding="4">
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

<!-- Sliders. The value shows above the thumb. controls:SliderValue.IsVisible="False" hides it. -->
<Slider Minimum="0" Maximum="5" TickFrequency="1" IsSnapToTickEnabled="True" Value="{Binding Brightness}" />
<Slider Minimum="60" Maximum="300" Value="{Binding LandingRate}" controls:SliderValue.IsVisible="False" />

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
<controls:Arrow Direction="Right" Foreground="{extensions:VatSysColour WindowBackground}" />
```

## DPI awareness

WPF content in vatSys has the correct scale only if Windows runs vatSys as a DPI-unaware application. Call `DpiAwareness.EnsureDpiAwareness()` when your plugin starts. This method sets the Windows compatibility setting for `vatSys.exe`. If the setting changes, the method restarts vatSys.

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

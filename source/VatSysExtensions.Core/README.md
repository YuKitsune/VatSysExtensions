# vatSys Extensions Core

A basic set of helpers and abstractions: the error window, the time provider, background work, and configuration files. The other VatSysExtensions packages use it.

```shell
dotnet add package VatSysExtensions.Core
```

The types are in the `VatSysExtensions.Core` namespace, and in its `BackgroundWork`, `Configuration`, and `Infrastructure` namespaces.

## Service collection

Register the services with the extension methods. You must also register the logging services.

```csharp
var services = new ServiceCollection()
    .AddLogging()
    .AddErrorWindow("My Plugin") // The name that shows with the errors
    .AddTimeProvider()
    .AddWorkQueue();
```

## Error window

`IErrorWindow` shows errors to the user in the vatSys error window. The error window shows each message one time each minute at most. It does not write to the log. Use a logger for the information that the developers need.

```csharp
errorWindow.Show($"Could not load the configuration: {exception.Message}");
```

## Time provider

Use `System.TimeProvider` to get the current time. On .NET Framework, `TimeProvider` comes from the `Microsoft.Bcl.TimeProvider` package, which this package references.

`AddTimeProvider` registers `TimeProvider.System`. To use a different time (for example, `FakeTimeProvider` from the `Microsoft.Extensions.TimeProvider.Testing` package in tests), register your `TimeProvider` before you call `AddTimeProvider`.

`IClock`, `SystemClock`, and `AddClock` are obsolete. Use `TimeProvider` in their place.

## Background work

`WorkQueue` does work items one at a time, in the sequence that they were added. Work items that change the same state do not need a lock if they use the same queue.

```csharp
workQueue.Enqueue(async () => await UpdateSequence());
```

`BackgroundTask` runs a long-running worker that you can start and stop. Make one for each worker.

If a work item throws an exception, the queue writes the exception to the log. It does not show the exception in the vatSys error window.

## Configuration

`ConfigurationLocator` finds a configuration file. It searches these directories in this sequence:

1. `Profile\Plugins\Configs\<name>`, for each name that you give
2. `Profile\Plugins\Configs`
3. `Profile\Plugins`
4. `Profile`
5. The directory of the plugin or the extension

```csharp
// A plugin
var path = ConfigurationLocator.LocateConfigurationFile(typeof(MyPlugin).Assembly, "MyPlugin.json", "My Plugin");

// An extension. The extension host loads the assembly from bytes, thus the assembly has no location.
var directory = Path.GetDirectoryName(extensionContext.AssemblyPath);
var path = ConfigurationLocator.LocateConfigurationFile(directory, "MyExtension.json", "My Extension");
```

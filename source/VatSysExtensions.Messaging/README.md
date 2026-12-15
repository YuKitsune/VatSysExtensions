# vatSys Extensions Messaging

Inter-plugin messaging: messages, requests, and broadcasts between the plugins and the extensions in the same vatSys process.

```shell
dotnet add package VatSysExtensions.Messaging
```

Register the messenger with the mailbox name of your plugin. Use a reverse DNS name.

```csharp
var services = new ServiceCollection()
    .AddLogging()
    .AddErrorWindow("My Plugin")
    .AddPluginMessenger("dev.example.my-plugin");
```

## Messages between plugins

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

### Messages inside a plugin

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

The [Tag List extension](../TagListExtension) uses this pattern.

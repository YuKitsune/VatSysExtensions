# vatSys Extensions Messaging MediatR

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

The serializer converts the payload to the notification or the request, and the response to the reply. The handlers run on the thread of the messenger. Use `IGuiInvoker` to change the UI from a handler (see [The UI thread](../VatSysExtensions.Wpf/README.md#the-ui-thread)).

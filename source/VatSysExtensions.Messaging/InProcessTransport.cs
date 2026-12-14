using System.Collections.Concurrent;
using SharedEnvelope = System.Collections.Generic.IDictionary<string, object>;
// Item1 is the queue of envelopes. Item2 is the semaphore, which counts the envelopes in the queue.
//
// Do not change this to a record, a class, or a struct that VatSysExtensions.Messaging declares. In .NET, the identity
// of a type includes the assembly that contains it. Each plugin merges its own copy of VatSysExtensions.Messaging into
// its assembly (or loads its own VatSysExtensions.Messaging.dll), thus a type that VatSysExtensions.Messaging declares
// is a different type in each plugin, also if the name, the members, and the version are the same. The other plugins then cannot cast the value in the AppDomain slot.
//
// System.Tuple, ConcurrentQueue, IDictionary, and SemaphoreSlim are in mscorlib and System. vatSys loads these
// assemblies one time for the process, thus all the plugins have the same types. Do not use ValueTuple: on .NET
// Framework it can come from the System.ValueTuple package, and plugins can load different copies of that package.
using SharedMailbox = System.Tuple<
    System.Collections.Concurrent.ConcurrentQueue<System.Collections.Generic.IDictionary<string, object>>,
    System.Threading.SemaphoreSlim>;

namespace VatSysExtensions.Messaging;

/// <summary>
/// Moves envelopes between the plugins in the same vatSys process. The envelopes stay in memory.
/// </summary>
/// <remarks>
/// <para>
/// Each plugin can contain its own copy of VatSysExtensions.Messaging (for example, with ILMerge), and the copies can
/// have different versions. The CLR thinks that the types in each copy are different types. Thus, the state that the
/// plugins share contains only .NET Framework types, and it is kept in the data slots of the AppDomain.
/// </para>
/// <para>
/// Do not change the shared state contract (the slot names, the types, and the envelope keys).
/// If you must change it, use new slot names (for example, <c>v2</c>).
/// You can add new envelope keys. Older copies ignore the keys that they do not know.
/// </para>
/// </remarks>
public class InProcessTransport : IMessageTransport
{
    // Value: ConcurrentDictionary<string, SharedMailbox>. The key is the mailbox name.
    const string MailboxesSlotName = "VatSysExtensions.Messaging.InProcess.v1.Mailboxes";

    // Value: ConcurrentDictionary<string, bool>. The keys are the names of the open mailboxes. The values are not used.
    const string OpenMailboxesSlotName = "VatSysExtensions.Messaging.InProcess.v1.OpenMailboxes";

    // The slots of vatSysToolbox, the old name of this library. They have the same contract as the slots above. The
    // plugins that use vatSysToolbox use only these slots. This transport uses both sets of slots, so that the plugins
    // that use vatSysToolbox and the plugins that use this library can send messages to each other.
    const string LegacyMailboxesSlotName = "vatSysToolbox.Messaging.InProcess.v1.Mailboxes";
    const string LegacyOpenMailboxesSlotName = "vatSysToolbox.Messaging.InProcess.v1.OpenMailboxes";

    // The values are strings, except PayloadKey, which is a byte array.
    const string IdKey = "Id";
    const string KindKey = "Kind";
    const string SenderKey = "Sender";
    const string TypeKey = "Type";
    const string ContentTypeKey = "ContentType";
    const string PayloadKey = "Payload";
    const string CorrelationIdKey = "CorrelationId";
    const string ErrorKey = "Error";

    readonly ConcurrentDictionary<string, SharedMailbox> _mailboxes =
        GetOrCreateSlot<ConcurrentDictionary<string, SharedMailbox>>(MailboxesSlotName);

    readonly ConcurrentDictionary<string, bool> _openMailboxes =
        GetOrCreateSlot<ConcurrentDictionary<string, bool>>(OpenMailboxesSlotName);

    readonly ConcurrentDictionary<string, SharedMailbox> _legacyMailboxes =
        GetOrCreateSlot<ConcurrentDictionary<string, SharedMailbox>>(LegacyMailboxesSlotName);

    readonly ConcurrentDictionary<string, bool> _legacyOpenMailboxes =
        GetOrCreateSlot<ConcurrentDictionary<string, bool>>(LegacyOpenMailboxesSlotName);

    /// <inheritdoc/>
    public IMailbox OpenMailbox(string mailboxName)
    {
        // Open the mailbox in both sets of slots, so that the plugins that use either set can find it
        if (!_legacyOpenMailboxes.TryAdd(mailboxName, true))
        {
            throw new MessagingException($"The mailbox {mailboxName} is already open.");
        }

        if (!_openMailboxes.TryAdd(mailboxName, true))
        {
            _legacyOpenMailboxes.TryRemove(mailboxName, out _);
            throw new MessagingException($"The mailbox {mailboxName} is already open.");
        }

        return new Mailbox(
            mailboxName,
            GetOrCreateMailbox(mailboxName),
            () =>
            {
                _openMailboxes.TryRemove(mailboxName, out _);
                _legacyOpenMailboxes.TryRemove(mailboxName, out _);
            });
    }

    /// <inheritdoc/>
    public void Send(string recipient, Envelope envelope)
    {
        Enqueue(recipient, envelope);
    }

    /// <inheritdoc/>
    public Task SendAsync(string recipient, Envelope envelope, CancellationToken cancellationToken)
    {
        Send(recipient, envelope);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public void Broadcast(Envelope envelope)
    {
        // A mailbox can be open in both sets of slots. Send the envelope to it only one time.
        foreach (var mailboxName in _openMailboxes.Keys.Union(_legacyOpenMailboxes.Keys))
        {
            if (mailboxName != envelope.Sender)
                Enqueue(mailboxName, envelope);
        }
    }

    /// <inheritdoc/>
    public Task BroadcastAsync(Envelope envelope, CancellationToken cancellationToken)
    {
        Broadcast(envelope);
        return Task.CompletedTask;
    }

    void Enqueue(string mailboxName, Envelope envelope)
    {
        var mailbox = GetOrCreateMailbox(mailboxName);
        mailbox.Item1.Enqueue(ToSharedEnvelope(envelope));
        mailbox.Item2.Release();
    }

    // Each mailbox has one queue, and both sets of slots contain it, so that the envelopes from all the plugins go into
    // the same queue. The plugins that use vatSysToolbox see only the legacy slot. Thus, if the legacy slot has a queue
    // for the mailbox, that queue is the queue of the mailbox.
    SharedMailbox GetOrCreateMailbox(string mailboxName)
    {
        var mailbox = _legacyMailboxes.GetOrAdd(
            mailboxName,
            name => _mailboxes.GetOrAdd(
                name,
                _ => Tuple.Create(new ConcurrentQueue<SharedEnvelope>(), new SemaphoreSlim(0))));

        _mailboxes[mailboxName] = mailbox;
        return mailbox;
    }

    static T GetOrCreateSlot<T>(string slotName) where T : class, new()
    {
        // All the copies of VatSysExtensions.Messaging get the same instance of an interned string.
        // Thus, all the copies use the same lock.
        lock (string.Intern(slotName))
        {
            var value = AppDomain.CurrentDomain.GetData(slotName);
            if (value is null)
            {
                value = new T();
                AppDomain.CurrentDomain.SetData(slotName, value);
            }

            return value as T ?? throw new MessagingException(
                $"The AppDomain slot {slotName} contains a {value.GetType()}. The expected type is {typeof(T)}.");
        }
    }

    static SharedEnvelope ToSharedEnvelope(Envelope envelope)
    {
        // Copy the payload, so that a change to the array by the sender or by a recipient does not change the data
        // that other plugins receive.
        var sharedEnvelope = new Dictionary<string, object>
        {
            [IdKey] = envelope.Id,
            [KindKey] = envelope.Kind.ToString(),
            [SenderKey] = envelope.Sender,
            [TypeKey] = envelope.Type,
            [ContentTypeKey] = envelope.ContentType,
            [PayloadKey] = envelope.Payload.ToArray()
        };

        if (envelope.CorrelationId is not null)
            sharedEnvelope[CorrelationIdKey] = envelope.CorrelationId;

        if (envelope.Error is not null)
            sharedEnvelope[ErrorKey] = envelope.Error;

        return sharedEnvelope;
    }

    static Envelope ToEnvelope(SharedEnvelope sharedEnvelope)
    {
        var kindName = GetRequiredValue<string>(sharedEnvelope, KindKey);
        if (!Enum.TryParse<EnvelopeKind>(kindName, out var kind))
        {
            throw new MessagingException($"The envelope kind {kindName} is not known.");
        }

        return new Envelope(
            GetRequiredValue<string>(sharedEnvelope, IdKey),
            kind,
            GetRequiredValue<string>(sharedEnvelope, SenderKey),
            GetRequiredValue<string>(sharedEnvelope, TypeKey),
            GetRequiredValue<string>(sharedEnvelope, ContentTypeKey),
            GetRequiredValue<byte[]>(sharedEnvelope, PayloadKey),
            GetOptionalValue<string>(sharedEnvelope, CorrelationIdKey),
            GetOptionalValue<string>(sharedEnvelope, ErrorKey));
    }

    static T GetRequiredValue<T>(SharedEnvelope sharedEnvelope, string key) where T : class
    {
        return GetOptionalValue<T>(sharedEnvelope, key)
            ?? throw new MessagingException($"The envelope does not contain the value {key}.");
    }

    static T? GetOptionalValue<T>(SharedEnvelope sharedEnvelope, string key) where T : class
    {
        if (!sharedEnvelope.TryGetValue(key, out var value))
            return null;

        return value as T ?? throw new MessagingException(
            $"The envelope value {key} is a {value.GetType()}. The expected type is {typeof(T)}.");
    }

    class Mailbox(string mailboxName, SharedMailbox sharedMailbox, Action close) : IMailbox
    {
        Action? _close = close;

        public async Task<Envelope> Receive(CancellationToken cancellationToken)
        {
            // The semaphore count is the same as the number of envelopes in the queue.
            await sharedMailbox.Item2.WaitAsync(cancellationToken).ConfigureAwait(false);
            if (!sharedMailbox.Item1.TryDequeue(out var sharedEnvelope))
            {
                throw new MessagingException($"The mailbox {mailboxName} is empty.");
            }

            return ToEnvelope(sharedEnvelope);
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref _close, null)?.Invoke();
        }
    }
}

using Microsoft.Extensions.Logging;

namespace VatSysExtensionHost;

/// <summary>
/// One entry in the log of an extension.
/// </summary>
/// <param name="Time">The time in UTC.</param>
/// <param name="Level">The level of the entry.</param>
/// <param name="Category">The category. Usually the full name of the class that wrote the entry.</param>
/// <param name="Message">The message.</param>
/// <param name="Exception">The exception, or <c>null</c> if the entry has no exception.</param>
public record LogEntry(DateTimeOffset Time, LogLevel Level, string Category, string Message, Exception? Exception)
{
    public string Text
    {
        get
        {
            // The short name of the class is sufficient, and it keeps the lines short
            var shortCategory = Category.Substring(Category.LastIndexOf('.') + 1);
            var text = $"{Time:HH:mm:ss} {Level} {shortCategory}: {Message}";
            return Exception is null ? text : $"{text}{Environment.NewLine}{Exception}";
        }
    }
}

/// <summary>
/// The log of an extension. You can add entries from all threads.
/// </summary>
/// <remarks>
/// The log keeps only the newest <see cref="MaxEntries"/> entries, so that an extension that writes many logs does not use
/// all the memory. Each entry has an index that does not change when the log removes the old entries.
/// </remarks>
sealed class ExtensionLog
{
    public const int MaxEntries = 1000;

    readonly List<LogEntry> _entries = new();

    // The index of the first entry in _entries
    long _firstIndex;

    public void Add(LogLevel level, string category, string message, Exception? exception = null)
    {
        lock (_entries)
        {
            _entries.Add(new LogEntry(DateTimeOffset.UtcNow, level, category, message, exception));
            if (_entries.Count <= MaxEntries)
                return;

            _entries.RemoveAt(0);
            _firstIndex++;
        }
    }

    /// <summary>
    /// Removes all the entries.
    /// </summary>
    public void Clear()
    {
        lock (_entries)
        {
            _firstIndex += _entries.Count;
            _entries.Clear();
        }
    }

    /// <summary>
    /// Gets the entries from the index <paramref name="fromIndex"/>. If the log removed some of these entries, the
    /// result starts at the oldest entry that the log has.
    /// </summary>
    /// <param name="fromIndex">The index of the first entry to get. Use 0 to get all the entries.</param>
    /// <returns>The entries, and the index of the next entry that the log will add.</returns>
    public (IReadOnlyList<LogEntry> Entries, long NextIndex) GetEntries(long fromIndex)
    {
        lock (_entries)
        {
            var skip = (int)Math.Max(fromIndex - _firstIndex, 0);
            var nextIndex = _firstIndex + _entries.Count;
            return skip >= _entries.Count
                ? ([], nextIndex)
                : (_entries.GetRange(skip, _entries.Count - skip), nextIndex);
        }
    }
}

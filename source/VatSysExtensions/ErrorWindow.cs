using VatSysExtensions.Infrastructure;

namespace VatSysExtensions;

/// <summary>
/// Shows errors to the user in the vatSys error window. It does not write to the log. Use a logger for the
/// information that the developers need.
/// </summary>
public interface IErrorWindow
{
    /// <summary>
    /// Shows the message in the vatSys error window.
    /// </summary>
    /// <param name="message">The message for the user.</param>
    void Show(string message);
}

/// <summary>
/// Shows errors in the vatSys error window. The error window shows each message one time each minute at most, so that
/// the same error does not flood the error window. You can use this class from all threads.
/// </summary>
/// <param name="source">The name that shows with the errors in the vatSys error window.</param>
/// <param name="clock">Gives the time, to find when a message showed last.</param>
public class ErrorWindow(string source, IClock clock) : IErrorWindow
{
    static readonly TimeSpan RepeatInterval = TimeSpan.FromMinutes(1);

    readonly Dictionary<string, DateTimeOffset> _lastShownTimes = new();

    /// <inheritdoc/>
    public void Show(string message)
    {
        lock (_lastShownTimes)
        {
            var now = clock.UtcNow();

            if (_lastShownTimes.TryGetValue(message, out var lastShown) &&
                now - lastShown <= RepeatInterval)
                return;

            // The vatSys error window shows the message of the exception
            vatsys.Errors.Add(new Exception(message), source);
            _lastShownTimes[message] = now;
        }
    }
}

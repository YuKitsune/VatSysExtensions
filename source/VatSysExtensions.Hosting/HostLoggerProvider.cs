using Microsoft.Extensions.Logging;

namespace VatSysExtensions.Hosting;

/// <summary>
/// Sends the logs of an extension to the extension host. The callback has only .NET Framework types, because the
/// extension host has its own copy of <c>Microsoft.Extensions.Logging</c>.
/// </summary>
/// <param name="log">Gets the <see cref="LogLevel"/> as an integer, the category, the message, and the exception.</param>
sealed class HostLoggerProvider(Action<int, string, string, Exception?> log) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new HostLogger(categoryName, log);

    public void Dispose()
    {
    }

    sealed class HostLogger(string categoryName, Action<int, string, string, Exception?> log) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            log((int)logLevel, categoryName, formatter(state, exception), exception);
        }
    }
}

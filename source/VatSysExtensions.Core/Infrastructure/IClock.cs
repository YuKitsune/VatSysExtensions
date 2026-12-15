namespace VatSysExtensions.Core.Infrastructure;

/// <summary>
/// Gives the current time. Use a different clock in tests.
/// </summary>
[Obsolete("Use System.TimeProvider. Register it with AddTimeProvider.")]
public interface IClock
{
    /// <summary>
    /// Gives the current time in UTC.
    /// </summary>
    DateTimeOffset UtcNow();
}

/// <summary>
/// Gives the time of the system clock.
/// </summary>
[Obsolete("Use System.TimeProvider. Register it with AddTimeProvider.")]
public class SystemClock : IClock
{
    /// <inheritdoc/>
    public DateTimeOffset UtcNow() => DateTimeOffset.UtcNow;
}

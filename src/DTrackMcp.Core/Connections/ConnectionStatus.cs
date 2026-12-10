namespace DTrackMcp.Core.Connections;

/// <summary>Traffic light of an connection: green, yellow (API key expires soon), red (expired, 401, unreadable).</summary>
public enum StatusLevel
{
    Ok,
    Warning,
    Error,
}

/// <summary>Status of an connection's API key as the Manager shows it.</summary>
public sealed record ConnectionStatus(StatusLevel Level, string ExpiryText, string StatusText);

/// <summary>Classifies token expiry and the last authentication failure.</summary>
public static class ExpiryClassifier
{
    public const string NoToken = "no API key";

    public static ConnectionStatus Classify(Connection i, DateOnly today, bool tokenReadable = true)
    {
        if (!tokenReadable)
        {
            return new(StatusLevel.Error, ExpiryText(i, today), NoToken);
        }

        var days = DaysLeft(i, today);
        if (days < 0)
        {
            return new(StatusLevel.Error, "expired", i.LastAuthFailure is null ? "expired" : "401");
        }

        if (i.LastAuthFailure is not null)
        {
            return new(StatusLevel.Error, ExpiryText(i, today), "401");
        }

        if (days <= i.ReminderDays)
        {
            return new(StatusLevel.Warning, ExpiryText(i, today), "Replace API key");
        }

        return new(StatusLevel.Ok, ExpiryText(i, today), "OK");
    }

    public static string ExpiryText(Connection i, DateOnly today) => DaysLeft(i, today) switch
    {
        null => "no expiry",
        < 0 => "expired",
        0 => "today",
        1 => "in 1 day",
        var d => $"in {d} days",
    };

    /// <summary>Days until the token expires, or null when no expiry is known.</summary>
    public static int? DaysLeft(Connection i, DateOnly today) =>
        i.KeyExpiresAt is { } e ? DateOnly.FromDateTime(e.LocalDateTime).DayNumber - today.DayNumber : null;
}

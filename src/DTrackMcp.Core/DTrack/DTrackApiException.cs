namespace DTrackMcp.Core.DTrack;

public enum DTrackErrorKind
{
    Unauthorized,
    Forbidden,
    NotFound,
    BadRequest,
    RateLimited,
    Unavailable,
    Timeout,
    Network,
    InvalidResponse,
    UnsupportedVersion,
    TooLarge,
}

/// <summary>A failed REST call with an English message that says what to do.</summary>
public sealed class DTrackApiException(DTrackErrorKind kind, string message, int? status = null, Exception? inner = null)
    : Exception(message, inner)
{
    public DTrackErrorKind Kind { get; } = kind;

    public int? Status { get; } = status;

    /// <summary>Text for the audit log's result column.</summary>
    public string ShortResult => Kind switch
    {
        DTrackErrorKind.Unauthorized => "401 API key invalid",
        DTrackErrorKind.Forbidden => "403 no permission",
        DTrackErrorKind.NotFound => "404 not found",
        DTrackErrorKind.BadRequest => "400 bad request",
        DTrackErrorKind.RateLimited => "429 rate limited",
        DTrackErrorKind.Unavailable => "Dependency-Track unavailable",
        DTrackErrorKind.Timeout => "timeout",
        DTrackErrorKind.Network => "network error",
        DTrackErrorKind.UnsupportedVersion => "unsupported version",
        DTrackErrorKind.TooLarge => "too many items",
        _ => "invalid response",
    };
}

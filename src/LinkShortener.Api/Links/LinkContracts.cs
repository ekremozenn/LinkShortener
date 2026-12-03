namespace LinkShortener.Api.Links;

/// <param name="Url">Absolute http(s) URL to shorten.</param>
/// <param name="Alias">Optional custom code (3-32 chars: letters, digits, '-' and '_').</param>
/// <param name="ExpiresInDays">Optional lifetime in days (1-3650).</param>
public sealed record CreateLinkRequest(string Url, string? Alias = null, int? ExpiresInDays = null);

public sealed record LinkResponse(
    string Code,
    string ShortUrl,
    string TargetUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt,
    long Clicks,
    DateTimeOffset? LastClickedAt);

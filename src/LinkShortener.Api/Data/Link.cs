namespace LinkShortener.Api.Data;

public sealed class Link
{
    public int Id { get; set; }
    public required string Code { get; set; }
    public required string TargetUrl { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public long Clicks { get; set; }
    public DateTimeOffset? LastClickedAt { get; set; }
}

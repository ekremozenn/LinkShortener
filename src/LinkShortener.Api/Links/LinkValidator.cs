using System.Text.RegularExpressions;

namespace LinkShortener.Api.Links;

public static partial class LinkValidator
{
    private static readonly HashSet<string> ReservedCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        "api", "health", "openapi", "swagger", "admin",
    };

    [GeneratedRegex("^[A-Za-z0-9_-]{3,32}$")]
    private static partial Regex AliasRegex();

    public static Dictionary<string, string[]> Validate(CreateLinkRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.Url)
            || request.Url.Length > 2048
            || !Uri.TryCreate(request.Url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            errors["url"] = ["Url must be an absolute http or https URL (max 2048 characters)."];
        }

        if (request.Alias is not null)
        {
            if (!AliasRegex().IsMatch(request.Alias))
                errors["alias"] = ["Alias must be 3-32 characters: letters, digits, '-' or '_'."];
            else if (ReservedCodes.Contains(request.Alias))
                errors["alias"] = [$"'{request.Alias}' is reserved."];
        }

        if (request.ExpiresInDays is < 1 or > 3650)
            errors["expiresInDays"] = ["ExpiresInDays must be between 1 and 3650."];

        return errors;
    }
}

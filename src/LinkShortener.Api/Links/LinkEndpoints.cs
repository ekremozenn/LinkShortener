using LinkShortener.Api.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace LinkShortener.Api.Links;

public static class LinkEndpoints
{
    public const string CreatePolicy = "create-link";

    public static IEndpointRouteBuilder MapLinkEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/links").WithTags("Links");

        api.MapPost("/", CreateAsync).RequireRateLimiting(CreatePolicy).WithSummary("Create a short link");
        api.MapGet("/{code}", GetAsync).WithSummary("Get link details and click stats");
        api.MapDelete("/{code}", DeleteAsync).WithSummary("Delete a short link");

        app.MapGet("/{code}", RedirectAsync).WithTags("Redirect").WithSummary("Redirect to the target URL");

        return app;
    }

    private static async Task<Results<Created<LinkResponse>, ValidationProblem, ProblemHttpResult>> CreateAsync(
        CreateLinkRequest request, AppDbContext db, TimeProvider clock, HttpContext http, CancellationToken ct)
    {
        var errors = LinkValidator.Validate(request);
        if (errors.Count > 0)
            return TypedResults.ValidationProblem(errors);

        var now = clock.GetUtcNow();
        var link = new Link
        {
            Code = request.Alias ?? CodeGenerator.Create(),
            TargetUrl = request.Url,
            CreatedAt = now,
            ExpiresAt = request.ExpiresInDays is { } days ? now.AddDays(days) : null,
        };

        if (request.Alias is not null && await db.Links.AnyAsync(l => l.Code == request.Alias, ct))
            return AliasTaken(request.Alias);

        // Random codes: retry on the (very unlikely) collision.
        while (request.Alias is null && await db.Links.AnyAsync(l => l.Code == link.Code, ct))
            link.Code = CodeGenerator.Create();

        db.Links.Add(link);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (request.Alias is not null)
        {
            // Lost a race for the same alias.
            return AliasTaken(request.Alias);
        }

        var response = ToResponse(link, http.Request);
        return TypedResults.Created(response.ShortUrl, response);
    }

    private static async Task<Results<Ok<LinkResponse>, NotFound>> GetAsync(
        string code, AppDbContext db, HttpContext http, CancellationToken ct)
    {
        var link = await db.Links.AsNoTracking().SingleOrDefaultAsync(l => l.Code == code, ct);
        return link is null ? TypedResults.NotFound() : TypedResults.Ok(ToResponse(link, http.Request));
    }

    private static async Task<Results<NoContent, NotFound>> DeleteAsync(string code, AppDbContext db, CancellationToken ct)
    {
        var deleted = await db.Links.Where(l => l.Code == code).ExecuteDeleteAsync(ct);
        return deleted == 0 ? TypedResults.NotFound() : TypedResults.NoContent();
    }

    private static async Task<Results<RedirectHttpResult, NotFound, StatusCodeHttpResult>> RedirectAsync(
        string code, AppDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var link = await db.Links.AsNoTracking()
            .Where(l => l.Code == code)
            .Select(l => new { l.TargetUrl, l.ExpiresAt })
            .SingleOrDefaultAsync(ct);

        if (link is null)
            return TypedResults.NotFound();

        var now = clock.GetUtcNow();
        if (link.ExpiresAt is { } expiresAt && expiresAt <= now)
            return TypedResults.StatusCode(StatusCodes.Status410Gone);

        // Atomic increment: no read-modify-write race under concurrent clicks.
        await db.Links.Where(l => l.Code == code)
            .ExecuteUpdateAsync(s => s
                .SetProperty(l => l.Clicks, l => l.Clicks + 1)
                .SetProperty(l => l.LastClickedAt, now), ct);

        return TypedResults.Redirect(link.TargetUrl);
    }

    private static ProblemHttpResult AliasTaken(string alias) => TypedResults.Problem(
        title: "Alias already taken", detail: $"'{alias}' is already in use.", statusCode: StatusCodes.Status409Conflict);

    private static LinkResponse ToResponse(Link link, HttpRequest request) => new(
        link.Code,
        $"{request.Scheme}://{request.Host}/{link.Code}",
        link.TargetUrl,
        link.CreatedAt,
        link.ExpiresAt,
        link.Clicks,
        link.LastClickedAt);
}

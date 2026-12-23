using Microsoft.EntityFrameworkCore;
using Thumela.Api.Auth;
using Thumela.Core.Endpoints;
using Thumela.Infrastructure.Persistence;

namespace Thumela.Api.Endpoints;

public sealed record RegisterEndpointRequest(string Url, IReadOnlyList<string> EventTypes, string? Description);

public sealed record EndpointResponse(
    Guid Id,
    string Url,
    IReadOnlyList<string> EventTypes,
    string? Description,
    bool Enabled,
    DateTimeOffset CreatedAt);

public static class EndpointRoutes
{
    public static RouteGroupBuilder MapEndpointRoutes(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/v1/endpoints").WithTags("Endpoints");

        group.MapPost("/", RegisterAsync);
        group.MapGet("/", ListAsync);

        return group;
    }

    private static async Task<IResult> RegisterAsync(
        RegisterEndpointRequest request,
        ThumelaDbContext database,
        IApplicationContext application,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var failures = Validate(request);
        if (failures.Count > 0)
        {
            return Results.ValidationProblem(failures);
        }

        var endpoint = WebhookEndpoint.Register(
            application.ApplicationId,
            request.Url,
            request.EventTypes,
            request.Description,
            clock.GetUtcNow());

        database.Endpoints.Add(endpoint);
        await database.SaveChangesAsync(cancellationToken);

        return Results.Created($"/v1/endpoints/{endpoint.Id}", ToResponse(endpoint));
    }

    private static async Task<IResult> ListAsync(
        ThumelaDbContext database,
        IApplicationContext application,
        CancellationToken cancellationToken)
    {
        var endpoints = await database.Endpoints
            .AsNoTracking()
            .Where(endpoint => endpoint.ApplicationId == application.ApplicationId && endpoint.DeletedAt == null)
            .OrderBy(endpoint => endpoint.CreatedAt)
            .ToListAsync(cancellationToken);

        return Results.Ok(endpoints.Select(ToResponse).ToList());
    }

    private static Dictionary<string, string[]> Validate(RegisterEndpointRequest request)
    {
        var failures = new Dictionary<string, string[]>(StringComparer.Ordinal);

        if (!Uri.TryCreate(request.Url, UriKind.Absolute, out var url)
            || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
        {
            failures[nameof(request.Url)] = ["Must be an absolute http or https URL."];
        }

        if (request.EventTypes is null || request.EventTypes.Count == 0)
        {
            failures[nameof(request.EventTypes)] = ["Subscribe to at least one event type."];
        }
        else if (request.EventTypes.Any(string.IsNullOrWhiteSpace))
        {
            failures[nameof(request.EventTypes)] = ["Event types cannot be blank."];
        }

        return failures;
    }

    private static EndpointResponse ToResponse(WebhookEndpoint endpoint) => new(
        endpoint.Id,
        endpoint.Url,
        endpoint.EventTypes,
        endpoint.Description,
        endpoint.IsEnabled,
        endpoint.CreatedAt);
}

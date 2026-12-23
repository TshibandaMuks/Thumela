using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Thumela.Api.Auth;
using Thumela.Core.Events;
using Thumela.Infrastructure.Persistence;

namespace Thumela.Api.Endpoints;

public sealed record PublishEventRequest(string Type, JsonElement Payload);

public sealed record PublishEventResponse(Guid Id, int Deliveries);

public sealed record EventResponse(
    Guid Id,
    string Type,
    JsonElement Payload,
    DateTimeOffset CreatedAt,
    IReadOnlyList<EventDeliveryResponse> Deliveries);

public sealed record EventDeliveryResponse(
    Guid Id,
    Guid EndpointId,
    string Status,
    int AttemptCount,
    DateTimeOffset NextAttemptAt);

public static class EventRoutes
{
    public static RouteGroupBuilder MapEventRoutes(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/v1/events").WithTags("Events");

        group.MapPost("/", PublishAsync);
        group.MapGet("/{id:guid}", GetAsync);

        return group;
    }

    private static async Task<IResult> PublishAsync(
        PublishEventRequest request,
        ThumelaDbContext database,
        IApplicationContext application,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Type))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                [nameof(request.Type)] = ["An event type is required, for example order.paid."],
            });
        }

        if (request.Payload.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                [nameof(request.Payload)] = ["Must be a JSON object or array."],
            });
        }

        var candidates = await database.Endpoints
            .Where(endpoint => endpoint.ApplicationId == application.ApplicationId && endpoint.DeletedAt == null)
            .ToListAsync(cancellationToken);

        var published = WebhookEvent.Publish(
            application.ApplicationId,
            request.Type,
            request.Payload.GetRawText(),
            idempotencyKey: null,
            candidates,
            clock.GetUtcNow());

        database.Events.Add(published);

        // One SaveChanges, so the event and its deliveries commit together. A crash here leaves
        // neither behind, which is what lets a 202 mean "this will be delivered" (FR-6, BR-1).
        await database.SaveChangesAsync(cancellationToken);

        return Results.Accepted(
            $"/v1/events/{published.Id}",
            new PublishEventResponse(published.Id, published.Deliveries.Count));
    }

    private static async Task<IResult> GetAsync(
        Guid id,
        ThumelaDbContext database,
        IApplicationContext application,
        CancellationToken cancellationToken)
    {
        var published = await database.Events
            .AsNoTracking()
            .Include(webhookEvent => webhookEvent.Deliveries)
            .FirstOrDefaultAsync(
                webhookEvent => webhookEvent.Id == id
                    && webhookEvent.ApplicationId == application.ApplicationId,
                cancellationToken);

        // Another application's event is reported as missing rather than forbidden, so the API
        // never confirms that an identifier exists outside the caller's own data (SEC-2).
        if (published is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Event not found.");
        }

        using var payload = JsonDocument.Parse(published.Payload);

        return Results.Ok(new EventResponse(
            published.Id,
            published.Type,
            payload.RootElement.Clone(),
            published.CreatedAt,
            [.. published.Deliveries.Select(delivery => new EventDeliveryResponse(
                delivery.Id,
                delivery.EndpointId,
                delivery.Status.ToString().ToLowerInvariant(),
                delivery.AttemptCount,
                delivery.NextAttemptAt))]));
    }
}

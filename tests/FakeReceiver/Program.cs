var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("FakeReceiver");

app.MapGet("/health", () => Results.Ok("fake-receiver up"));

app.MapPost("/ok", async (HttpContext context) =>
{
    using var reader = new StreamReader(context.Request.Body);
    var body = await reader.ReadToEndAsync(context.RequestAborted);

    logger.LogInformation(
        "Received webhook-id {WebhookId} ({Bytes} bytes): {Body}",
        context.Request.Headers["webhook-id"].ToString(),
        body.Length,
        body);

    return Results.Ok();
});

app.Run();

namespace Thumela.Core.Applications;

/// <summary>
/// One sending system. Owns every endpoint, event and delivery beneath it, and is the boundary
/// every query is scoped to.
/// </summary>
public sealed class Application
{
    private Application()
    {
    }

    public Guid Id { get; private init; }

    public string Name { get; private init; } = null!;

    public DateTimeOffset CreatedAt { get; private init; }

    public static Application Create(string name, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        Name = string.IsNullOrWhiteSpace(name)
            ? throw new ArgumentException("An application needs a name.", nameof(name))
            : name.Trim(),
        CreatedAt = now,
    };
}

namespace Thumela.Api.Auth;

/// <summary>
/// The application the current request belongs to. Every query is scoped through this, so tenant
/// isolation lives in one place rather than being repeated on each endpoint (SEC-2).
/// </summary>
public interface IApplicationContext
{
    Guid ApplicationId { get; }
}

namespace GameFrameX.Core.Middleware;

/// <summary>Returns null for routes using the application's normal replay policy.</summary>
public interface IPurchaseRequestReplayGuard
{
    Task<bool?> ClaimAsync(string replayKey, long expiresAt);
}

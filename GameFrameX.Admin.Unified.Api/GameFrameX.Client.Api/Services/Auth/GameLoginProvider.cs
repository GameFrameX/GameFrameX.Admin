using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.Services.Auth;

/// <summary>凭证类型只由已注册的验证器指定，拒绝未知字段、重复字段和无效参数。</summary>
public abstract class GameLoginProvider<TCredential> : IGameLoginProvider where TCredential : class
{
    private static readonly JsonSerializerOptions Options = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 8
    };

    public abstract string Name { get; }
    public virtual string GetPlatformId(long applicationId, long packageId)
    {
        return string.Empty;
    }

    public Task<GameLoginProof?> VerifyAsync(long applicationId, long packageId, JsonElement credential, CancellationToken cancellation)
    {
        TCredential? value;
        try
        {
            value = credential.Deserialize<TCredential>(Options);
        }
        catch (JsonException)
        {
            return Task.FromResult<GameLoginProof?>(null);
        }
        return value != null && Validate(value)
            ? VerifyCredentialAsync(applicationId, packageId, value, cancellation)
            : Task.FromResult<GameLoginProof?>(null);
    }

    protected static bool ValidText(string? value, int limit = 4096)
    {
        return !string.IsNullOrWhiteSpace(value) && value.Length <= limit && !value.Any(char.IsControl);
    }

    protected abstract bool Validate(TCredential credential);
    protected abstract Task<GameLoginProof?> VerifyCredentialAsync(long applicationId, long packageId,
        TCredential credential, CancellationToken cancellation);
}

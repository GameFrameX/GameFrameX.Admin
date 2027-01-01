using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.Services.Auth;

internal static class LoginCredentialJson
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 8
    };

    static LoginCredentialJson()
    {
        Options.MakeReadOnly(true);
    }
}

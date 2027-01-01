namespace GameFrameX.Core.Service.Application;

/// <summary>应用允许登录的方式和分包的渠道授权取交集，空集合不放行。</summary>
public static class ApplicationLoginSettings
{
    public const string Device = "device";
    public const string Password = "password";
    public const string Binding = "binding";
    public const string Session = "session";
    public const string WeChatMiniGame = "wechatminigame";

    public static readonly IReadOnlyList<string> Providers = GameLoginConfiguration.LoginProviderCatalog.Providers.Select(provider => provider.Name).ToArray();

    public static string[] Read(string? value)
    {
        return string.IsNullOrEmpty(value) ? Array.Empty<string>() : value.Split(',');
    }

    public static bool ValidName(string name)
    {
        return name is { Length: > 0 and <= 64 } &&
               name.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character is '-' or '_');
    }

    public static void ValidateGrants(string grants, string? enabled, string? previous)
    {
        var entries = Read(grants);
        if (grants.Length > 2048 || entries.Distinct().Count() != entries.Length)
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
        }

        foreach (var entry in entries)
        {
            var parts = entry.Split(':');
            if (parts.Length != 2 || !ValidName(parts[0]) || !Providers.Contains(parts[1]) ||
                (!Read(enabled).Contains(parts[1]) && !Read(previous).Contains(entry)))
            {
                throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
            }
        }
    }
}

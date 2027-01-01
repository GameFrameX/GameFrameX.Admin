using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Service.GameLoginConfiguration.Dto;

namespace GameFrameX.Core.Service.GameLoginConfiguration;

/// <summary>管理端表单和写入校验共用的登录参数定义。</summary>
public static class LoginProviderCatalog
{
    public const string ApplicationIdentifier = "appId";
    public const string ApplicationSecret = "appSecret";

    public static readonly IReadOnlyList<GameLoginConfigurationProviderResponse> Providers = new List<GameLoginConfigurationProviderResponse>
    {
        new() { Name = ApplicationLoginSettings.Device },
        new() { Name = ApplicationLoginSettings.Password },
        new() { Name = ApplicationLoginSettings.Binding },
        new() { Name = ApplicationLoginSettings.Session },
        new()
        {
            Name = ApplicationLoginSettings.WeChatMiniGame,
            SupportsSharedCredentials = true,
            Fields = new List<GameLoginConfigurationFieldResponse>
            {
                new() { Key = ApplicationIdentifier, Label = "AppId" },
                new() { Key = ApplicationSecret, Label = "AppSecret", Sensitive = true }
            }
        }
    };
}

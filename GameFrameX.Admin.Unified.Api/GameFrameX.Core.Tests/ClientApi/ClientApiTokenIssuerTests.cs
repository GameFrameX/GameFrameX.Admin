using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.Services.ClientApiOptions;
using GameFrameX.Core.Enum;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.ClientApi;

public class ClientApiTokenIssuerTests
{
    [Fact]
    public async Task AccessToken_ValidatesUserSubject()
    {
        var provider = FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60);
        var issuer = new ClientApiTokenIssuer(provider);
        var user = new GameUserEntity
        {
            Id = 1001,
            Status = GameUserStatus.Active,
        };

        var token = await issuer.IssueAsync(user, "Email");
        var validation = await issuer.ValidateAsync(token.Token);

        Assert.True(validation.IsValid);
        Assert.Equal(user.Id, validation.UserId);
        Assert.True(token.ExpireTime > DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    }

    [Fact]
    public async Task AccessToken_MissingSigningKey_RejectsValidation()
    {
        // 平台未配置 SigningKey 时，禁止回落到进程级或全局密钥，任何令牌都校验失败
        var provider = FakeOptionsProvider.WithoutTokenPolicy();
        var issuer = new ClientApiTokenIssuer(provider);

        var validation = await issuer.ValidateAsync("any.token.value");

        Assert.False(validation.IsValid);
    }

    [Theory]
    [InlineData(0, 1440)]
    [InlineData(30, 30)]
    [InlineData(20000, 10080)]
    public void ClientApiTokenLifetime_ClampHonorsPlatformRange(int configured, int expected)
    {
        // <=0 使用平台默认 1440；区间内原值；超过上限取上限 10080
        Assert.Equal(expected, ClientApiPlatformDefaults.ClampTokenLifetimeMinutes(configured));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(999, 999)]
    [InlineData(2595600, 2592000)]
    public void GameLoginTicketExpireTime_NormalizeHonorsPlatformRange(long offsetSeconds, long expectedOffsetSeconds)
    {
        const long now = 100000;
        var configuredExpireTime = offsetSeconds == 0 ? 0 : now + offsetSeconds;
        var expectedExpireTime = expectedOffsetSeconds == 0 ? 0 : now + expectedOffsetSeconds;

        Assert.Equal(expectedExpireTime, ClientApiPlatformDefaults.NormalizeGameLoginTicketExpireTime(configuredExpireTime, now));
    }

    // GamePlayer 票据的 claims、≤120 秒有效期与主库公钥验签在 GamePlayerRoleEndpointTests.Login_TicketCarriesSessionClaims_AndVerifiesWithPublishedMainDatabasePublicKey；
    // 旧 GamePlayerLoginRequest 对未知身份字段的拒绝随 GameRoleController 删除，正文身份字段现在被忽略（ChangeName_IgnoresBodyIdentityFields）。
}

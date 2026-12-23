using GameFrameX.Client.Api.Services.Auth;
using System.Text.RegularExpressions;
using GameFrameX.Client.Api.Services;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// C7 登录会话密钥签发：kid/secret 契约、租约落库、同应用过期行懒清理（SQLite 测试库，复用 ClientApiTestDb 模式）。
/// </summary>
public sealed class ClientApiSessionKeyIssuerTests
{
    private static readonly Regex KidWirePattern = new("^[A-Za-z0-9._-]{1,64}$", RegexOptions.Compiled);
    private static readonly Regex KidShapePattern = new(@"^[0-9a-f]{32}$", RegexOptions.Compiled);

    [Fact]
    public async Task Issue_PersistsKeyWithLeaseAlignedToExpire()
    {
        using (var db = new ClientApiTestDb())
        {
            db.InitBusinessTables(typeof(SessionKeyEntity));
            var issuer = new ClientApiSessionKeyIssuer(db.Repository<SessionKeyEntity>());
            var before = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var expireAt = before + 3600;

            var result = await issuer.IssueAsync(expireAt, db.TestApplication.Id);

            Assert.Matches(KidShapePattern, result.Kid);
            Assert.Matches(KidWirePattern, result.Kid);
            Assert.Matches("^[0-9a-f]{64}$", result.Secret);
            Assert.Equal(expireAt, result.ExpireTime);

            var saved = await db.MainDb.Queryable<SessionKeyEntity>().FirstAsync(e => e.Kid == result.Kid);
            Assert.NotNull(saved);
            Assert.Equal(result.Secret, GameFrameX.Core.Service.Business.SecretCrypto.Decrypt(saved.Secret));
            Assert.Equal(db.TestApplication.Id, saved.ApplicationId);
            Assert.Equal(expireAt, saved.ExpireTime);
            Assert.NotNull(saved.NotBeforeTime);
            Assert.InRange(saved.NotBeforeTime.Value, before - 5, DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 5);
            Assert.True(saved.IsEnabled);
            Assert.Contains("auto-issue", saved.Remark);
        }
    }

    [Fact]
    public async Task Issue_DeletesExpiredKeysFromMainDatabase_KeepsLiveKeys()
    {
        using (var db = new ClientApiTestDb())
        {
            db.InitBusinessTables(typeof(SessionKeyEntity));
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            db.MainDb.Insertable(new[]
            {
                Seed("sess-app-1-expired", now - 10, db.TestApplication.Id),
                Seed("sess-app-1-live", now + 3600, db.TestApplication.Id),
                Seed("sess-app-2-expired", now - 10, db.SeedApplication(202, "session-other").Id),
            }).ExecuteCommand();

            var issuer = new ClientApiSessionKeyIssuer(db.Repository<SessionKeyEntity>());
            await issuer.IssueAsync(now + 120, db.TestApplication.Id);

            var kids = await db.MainDb.Queryable<SessionKeyEntity>().Select(e => e.Kid).ToListAsync();
            Assert.DoesNotContain("sess-app-1-expired", kids);
            Assert.Contains("sess-app-1-live", kids);
            Assert.Contains("sess-app-2-expired", kids);
        }
    }

    private static SessionKeyEntity Seed(string kid, long expireTime, long applicationId)
    {
        return new SessionKeyEntity
        {
            ApplicationId = applicationId,
            Kid = kid,
            Secret = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
            NotBeforeTime = 0,
            ExpireTime = expireTime,
            IsEnabled = true,
            IsDeleted = false,
        };
    }
}
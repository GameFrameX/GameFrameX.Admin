using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Business.Game;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Core.Tests.GameApi;

internal static class PlayerBusinessTestContext
{
    /// <summary>
    /// 挂载玩家业务上下文；传入 packageId 时同时写入会话绑定（支付请求的分包必须等于它）。
    /// </summary>
    /// <param name="controller">目标控制器 / Target controller</param>
    /// <param name="db">测试主库 / Test main database</param>
    /// <param name="userId">玩家账号主键 / Player account primary key</param>
    /// <param name="applicationId">已验签应用，缺省为测试应用 / Verified application, defaults to the test application</param>
    /// <param name="packageId">登录分包，缺省不写会话绑定 / Login package; null leaves the session unbound</param>
    internal static T Attach<T>(T controller, ClientApiTestDb db, long userId, long? applicationId = null, long? packageId = null) where T : ControllerBase
    {
        var app = applicationId ?? db.TestApplication.Id;
        db.InitBusinessTables(typeof(AppSignatureKeyEntity), typeof(GameUserEntity), typeof(GameAppPlayerProfileEntity), typeof(GamePenaltyEntity));
        if (!db.MainDb.Queryable<GameUserEntity>().Any(x => x.Id == userId))
        {
            db.SeedUser(userId, "player-" + userId);
        }

        var kid = "player-test-" + app;
        if (!db.MainDb.Queryable<AppSignatureKeyEntity>().Any(x => x.Kid == kid))
        {
            db.MainDb.Insertable(new AppSignatureKeyEntity { ApplicationId = app, Kid = kid, Secret = "player-business-test", IsEnabled = true, IsDeleted = false }).ExecuteCommand();
        }

        var issuer = new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60));
        var user = db.MainDb.Queryable<GameUserEntity>().Single(x => x.Id == userId);
        var token = issuer.IssueAsync(user, "Test", app).GetAwaiter().GetResult();
        var services = new ServiceCollection()
            .AddSingleton(issuer)
            .AddSingleton(new ApplicationRuntimeResolver(db.MainDb))
            .AddSingleton(new ApplicationPlayerProfileService(db.MainDb))
            .BuildServiceProvider();
        db.AttachContext(controller);
        controller.HttpContext.RequestServices = services;
        var signatureKey = db.MainDb.Queryable<AppSignatureKeyEntity>().Single(x => x.Kid == kid);
        controller.HttpContext.Items[ApplicationRuntimeResolver.VerifiedSignatureKeyItem] = new VerifiedSignatureKey(signatureKey.Id, signatureKey.ApplicationId, signatureKey.Kid);
        controller.HttpContext.Request.Headers.Authorization = "Bearer " + token.Token;
        if (packageId.HasValue)
        {
            // 会话绑定：会话密钥行按登录分包写入，支付请求的分包必须等于它。
            db.InitBusinessTables(typeof(SessionKeyEntity));
            var identity = issuer.ValidateAsync(token.Token).GetAwaiter().GetResult();
            new ClientApiSessionKeyIssuer(db.Repository<SessionKeyEntity>())
                .IssueAsync(DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 3600, app, identity.SessionKeyId, packageId.Value)
                .GetAwaiter().GetResult();
        }

        return controller;
    }
}
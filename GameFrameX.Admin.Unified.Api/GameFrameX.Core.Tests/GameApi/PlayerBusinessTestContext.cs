using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Business.Game;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Core.Tests.GameApi;

internal static class PlayerBusinessTestContext
{
    internal static T Attach<T>(T controller, ClientApiTestDb db, long userId, long? applicationId = null) where T : Controller
    {
        var app = applicationId ?? db.TestApplication.Id;
        db.InitBusinessTables(typeof(AppSignatureKeyEntity), typeof(GameUserEntity), typeof(GameAppPlayerProfileEntity), typeof(GamePenaltyEntity));
        if (!db.MainDb.Queryable<GameUserEntity>().Any(x => x.Id == userId))
            db.SeedUser(userId, "player-" + userId);
        var kid = "player-test-" + app;
        if (!db.MainDb.Queryable<AppSignatureKeyEntity>().Any(x => x.Kid == kid))
            db.MainDb.Insertable(new AppSignatureKeyEntity { ApplicationId = app, Kid = kid, Secret = "player-business-test", IsEnabled = true, IsDeleted = false }).ExecuteCommand();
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
        return controller;
    }
}

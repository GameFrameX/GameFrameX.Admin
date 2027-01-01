using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.GameAccount;
using GameFrameX.Client.Api.GameAccount.Dto;
using GameFrameX.Client.Api.Services;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Core.Enum;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;

namespace GameFrameX.Core.Tests.ClientApi;

internal static class ClientIdentityTestContext
{
    public static Microsoft.AspNetCore.Http.IHttpContextAccessor Accessor(ClientApiTestDb db)
    {
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        ApplyCredential(db, context, db.TestApplication.Id);
        return new Microsoft.AspNetCore.Http.HttpContextAccessor { HttpContext = context };
    }

    public static void Attach(ClientApiTestDb db, Microsoft.AspNetCore.Mvc.ControllerBase controller, string? action = null)
    {
        db.InitBusinessTables(typeof(GameAppPlayerProfileEntity), typeof(GamePenaltyEntity), typeof(GameAppPackageEntity));
        if (!db.MainDb.Queryable<GameAppPackageEntity>().Any(x => x.Id == CommerceTestContext.PackageId))
        {
            db.SeedPackage(CommerceTestContext.PackageId, "identity.fixture");
        }

        db.AttachContext(controller);
        if (action != null)
        {
            controller.Request.Path = "/api/" + controller.GetType().Name.Replace("Controller", string.Empty) + "/" + action;
        }

        // 使用真实持久化密钥验证签名；完整请求体和 MVC 绑定由 PostgreSQL HTTP 用例覆盖。
        ApplyCredential(db, controller.HttpContext, db.TestApplication.Id);
    }

    public static void ApplyCredential(ClientApiTestDb db, Microsoft.AspNetCore.Http.HttpContext context, long applicationId)
    {
        ApplyCredential(db.MainDb, context, applicationId);
    }

    internal static void ApplyCredential(global::SqlSugar.ISqlSugarClient database, Microsoft.AspNetCore.Http.HttpContext context, long applicationId)
    {
        database.CodeFirst.InitTables(typeof(AppSignatureKeyEntity));
        var key = database.Queryable<AppSignatureKeyEntity>().First(x => x.ApplicationId == applicationId);
        if (key == null)
        {
            key = new AppSignatureKeyEntity
            {
                ApplicationId = applicationId, Kid = "identity-fixture-" + applicationId,
                Secret = "identity-fixture-secret", IsEnabled = true
            };
            Application.ReadServiceTestAuthorization.Insert(database, key);
        }

        ClientApiTestDb.SignRequest(database, context, key);
    }
}
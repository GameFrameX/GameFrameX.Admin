using GameFrameX.Core.Tests.GameApi;
using GameFrameX.Entity.Business.Game.App;
using Microsoft.AspNetCore.Mvc;

namespace GameFrameX.Core.Tests.ClientApi;

internal static class CommerceTestContext
{
    /// <summary>测试夹具的分包主键（属于测试应用，支付请求与会话绑定都用它）。</summary>
    internal const long PackageId = 7001;

    internal static void Attach(ControllerBase controller, ClientApiTestDb db, long userId = 1001)
    {
        db.InitBusinessTables(typeof(GameAppPackageEntity));
        if (!db.MainDb.Queryable<GameAppPackageEntity>().Any(x => x.Id == PackageId))
        {
            db.SeedPackage(PackageId, "commerce.fixture");
        }

        PlayerBusinessTestContext.Attach(controller, db, userId, packageId: PackageId);
        controller.HttpContext.Items[PaymentOptionSettingProvider.PackageIdKey] = PackageId;
    }

    internal static void UseForeignPackage(ControllerBase controller, ClientApiTestDb db)
    {
        db.SeedApplication(8_000_000_002, "callback-other");
        db.SeedPackage(6002, "callback.other", 8_000_000_002);
        controller.HttpContext.Items[PaymentOptionSettingProvider.PackageIdKey] = 6002L;
    }
}
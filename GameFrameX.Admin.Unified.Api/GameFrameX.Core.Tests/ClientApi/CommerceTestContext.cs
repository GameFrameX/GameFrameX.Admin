using GameFrameX.Core.Tests.GameApi;
using GameFrameX.Entity.Business.Game.App;
using Microsoft.AspNetCore.Mvc;

namespace GameFrameX.Core.Tests.ClientApi;

internal static class CommerceTestContext
{
    internal static void Attach(Controller controller, ClientApiTestDb db, long userId = 1001)
    {
        db.InitBusinessTables(typeof(GameAppPackageEntity));
        if (!db.MainDb.Queryable<GameAppPackageEntity>().Any(x => x.Id == 7001))
            db.SeedPackage(7001, "commerce.fixture");
        PlayerBusinessTestContext.Attach(controller, db, userId);
        controller.HttpContext.Items[PaymentOptionSettingProvider.PackageIdKey] = 7001L;
    }

    internal static void UseForeignPackage(Controller controller, ClientApiTestDb db)
    {
        db.SeedApplication(8_000_000_002, "callback-other");
        db.SeedPackage(6002, "callback.other", 8_000_000_002);
        controller.HttpContext.Items[PaymentOptionSettingProvider.PackageIdKey] = 6002L;
    }
}

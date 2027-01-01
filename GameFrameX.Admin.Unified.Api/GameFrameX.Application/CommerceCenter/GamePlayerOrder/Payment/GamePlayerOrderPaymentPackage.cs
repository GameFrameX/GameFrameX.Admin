using GameFrameX.Core.Localization.Errors;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game.App;
using SqlSugar;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>建单和渠道配置共用的分包归属及继承规则。</summary>
public static class GamePlayerOrderPaymentPackage
{
    public static bool PackageMatchesScope(GameAppPackageEntity? package)
    {
        return package != null && package.IsEnabled == true && package.IsDeleted == false && package.ApplicationId > 0;
    }

    /// <summary>关闭优先，继承时禁止任何自有槽位，母包必须同应用且直接提供配置。</summary>
    public static GameAppPackageEntity? ResolveEffectivePackage(ISqlSugarClient db, GameAppPackageEntity source)
    {
        return ResolveEffectivePackage(db, source, out _);
    }

    public static GameAppPackageEntity? ResolveEffectivePackage(ISqlSugarClient db, GameAppPackageEntity source, out string reason)
    {
        reason = ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired);
        if (!PackageMatchesScope(source))
        {
            return null;
        }

        if (source.PlatformInheritanceMode == InheritanceModeEnum.Override)
        {
            return source;
        }

        reason = "分包已关闭支付";
        if (source.PlatformInheritanceMode != InheritanceModeEnum.Inherit)
        {
            return null;
        }

        reason = "继承与自有配置冲突";
        if (db.Queryable<GamePaymentConfigEntity>().ClearFilter().Any(x => x.PackageId == source.Id && x.IsDeleted == false))
        {
            return null;
        }

        reason = "继承不成立";
        if (source.PackageKind != PackageKindEnum.Derived || source.ParentPackageId is not > 0 || source.ParentPackageId == source.Id)
        {
            return null;
        }

        var parentId = source.ParentPackageId.Value;
        var parent = db.Queryable<GameAppPackageEntity>().ClearFilter().First(x => x.Id == parentId && x.ApplicationId == source.ApplicationId);
        if (parent == null || parent.ParentPackageId != null || parent.PackageKind == PackageKindEnum.Derived ||
            parent.PlatformInheritanceMode == InheritanceModeEnum.Inherit)
        {
            return null;
        }

        reason = "母包支付已关闭";
        return PackageMatchesScope(parent) && parent.PlatformInheritanceMode == InheritanceModeEnum.Override ? parent : null;
    }

    public static string MissingReason(ISqlSugarClient db, GameAppPackageEntity source, string channel, bool sandbox)
    {
        if (source.PlatformInheritanceMode == InheritanceModeEnum.Inherit)
        {
            return "母包缺配置";
        }

        return db.Queryable<GamePaymentConfigEntity>().ClearFilter().Any(c => c.PackageId == source.Id && c.ApplicationId == source.ApplicationId &&
                                                                              c.PayChannel == channel && c.IsSandbox == sandbox && c.IsDeleted == false && c.IsEnabled == false)
            ? "支付配置已停用"
            : "缺配置";
    }
}
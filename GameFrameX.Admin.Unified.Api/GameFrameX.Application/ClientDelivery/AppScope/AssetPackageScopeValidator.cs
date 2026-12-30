using GameFrameX.Entity.Business.Game.Resource;

namespace GameFrameX.Application.ClientDelivery.AppScope;

/// <summary>校验资源包定义存在。</summary>
public static class AssetPackageScopeValidator
{
    /// <summary>
    /// 校验版本引用的资源包定义存在。
    /// </summary>
    public static async Task ValidateAsync(string? assetPackageName, ISugarQueryable<GameAppAssetPackageEntity> assetPackageQuery)
    {
        var normalizedName = assetPackageName?.Trim() ?? string.Empty;
        if (normalizedName.Length == 0)
        {
            throw BusinessError.Oh(PlatformConfigErrorCode.PackageNameRequired);
        }

        var exists = await assetPackageQuery
                           .Where(u => u.Name == normalizedName)
                           .AnyAsync();
        if (!exists)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
    }
}
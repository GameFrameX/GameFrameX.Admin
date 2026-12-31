using GameFrameX.Entity.Business.Game.Release;

namespace GameFrameX.Core.Service.Business;

/// <summary>管理端查重和打包机上报共用版本维度。调用方保留自身过滤器以及渠道、平台和来源版本条件。</summary>
public static class PackageVersionQuery
{
    public static ISugarQueryable<GameAppAssetPackageVersionEntity> Assets(
        ISugarQueryable<GameAppAssetPackageVersionEntity> query, long applicationId, string packageName,
        string applicationVersion, string language, string assetPackageName)
    {
        return query.Where(version => version.ApplicationId == applicationId && version.IsDeleted == false
                                                                             && version.Package == packageName && version.AppVersion == applicationVersion
                                                                             && version.Language == language && version.AssetPackageName == assetPackageName);
    }

    public static ISugarQueryable<GameAppReleaseVersionEntity> Releases(
        ISugarQueryable<GameAppReleaseVersionEntity> query, long applicationId, string packageName,
        string applicationVersion, string language)
    {
        return query.Where(version => version.ApplicationId == applicationId && version.IsDeleted == false
                                                                             && version.Package == packageName && version.AppVersion == applicationVersion && version.Language == language);
    }
}
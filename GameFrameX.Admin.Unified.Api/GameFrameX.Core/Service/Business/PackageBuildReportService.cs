using GameFrameX.Core.Const;
using GameFrameX.Core.Service.Application;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Business.Game.Release;
using Microsoft.AspNetCore.Http;

namespace GameFrameX.Core.Service.Business;

/// <summary>在机器凭证已验证的应用内写入分包版本。版本冲突交由调用端处理。</summary>
public sealed class PackageBuildReportService : ITransientDependency
{
    private readonly SqlSugarRepository<GameAppPackageEntity> _packages;
    private readonly SqlSugarRepository<GameAppAssetPackageVersionEntity> _assetVersions;
    private readonly SqlSugarRepository<GameAppReleaseVersionEntity> _releaseVersions;

    public PackageBuildReportService(
        SqlSugarRepository<GameAppPackageEntity> packages,
        SqlSugarRepository<GameAppAssetPackageVersionEntity> assetVersions,
        SqlSugarRepository<GameAppReleaseVersionEntity> releaseVersions)
    {
        _packages = packages;
        _assetVersions = assetVersions;
        _releaseVersions = releaseVersions;
    }

    /// <summary>返回是否识别上报类型。分包归属校验先于上报类型判断。</summary>
    public Task<bool> ReportAsync(long applicationId, PackageBuildReportRequest input)
    {
        return SqlSugarTransactionRunner.ExecuteMainAsync(_packages.Context, async () =>
        {
            var package = await ApplicationResourceQuery.EnabledPackages(_packages.Context, applicationId)
                .FirstAsync(candidate => candidate.Id == input.PackageId);
            if (package == null)
            {
                throw new BadHttpRequestException("分包归属不一致", StatusCodes.Status404NotFound);
            }

            var language = string.IsNullOrWhiteSpace(input.Language) ? GameDimensionConst.LanguageDefault : input.Language;
            switch (input.ReportType?.Trim().ToLowerInvariant())
            {
                case "asset":
                    await UpsertAssetVersionAsync(package, input, language);
                    return true;
                case "release":
                    await UpsertReleaseVersionAsync(package, input, language);
                    return true;
                default:
                    return false;
            }
        }, static _ => false);
    }

    /// <summary>
    /// 资源包版本在已验证应用内幂等 upsert（Package + AppVersion + AssetPackageName + Language）。
    /// </summary>
    private async Task UpsertAssetVersionAsync(GameAppPackageEntity package, PackageBuildReportRequest input, string language)
    {
        var existing = await PackageVersionQuery.Assets(_assetVersions.AsQueryable(), package.ApplicationId,
            package.PackageName, input.AppVersion, language, input.AssetPackageName).FirstAsync();

        if (existing != null)
        {
            existing.ResourceVersion = input.ResourceVersion;
            existing.RootPath = input.RootPath;
            existing.Platform = package.PlatformCode;
            existing.Channel = package.ChannelCode;
            await _assetVersions.UpdateWithOptimisticLockAsync(existing);
            return;
        }

        var entity = new GameAppAssetPackageVersionEntity
        {
            ApplicationId = package.ApplicationId,
            Package = package.PackageName,
            Platform = package.PlatformCode,
            Channel = package.ChannelCode,
            AppVersion = input.AppVersion,
            AssetPackageName = input.AssetPackageName,
            ResourceVersion = input.ResourceVersion,
            RootPath = input.RootPath,
            Language = language,
            Description = string.Empty
        };
        await _assetVersions.InsertAsync(entity);
    }

    /// <summary>
    /// 整包版本在已验证应用内幂等 upsert（Package + AppVersion + Language），重试不改变归属。
    /// </summary>
    private async Task UpsertReleaseVersionAsync(GameAppPackageEntity package, PackageBuildReportRequest input, string language)
    {
        var existing = await PackageVersionQuery.Releases(_releaseVersions.AsQueryable(), package.ApplicationId,
            package.PackageName, input.AppVersion, language).FirstAsync();

        if (existing != null)
        {
            existing.DownloadUrl = input.DownloadUrl;
            existing.Platform = package.PlatformCode;
            existing.Channel = package.ChannelCode;
            await _releaseVersions.UpdateWithOptimisticLockAsync(existing);
            return;
        }

        var entity = new GameAppReleaseVersionEntity
        {
            ApplicationId = package.ApplicationId,
            Package = package.PackageName,
            Platform = package.PlatformCode,
            Channel = package.ChannelCode,
            AppVersion = input.AppVersion,
            // 上报协议没有来源版本维度，新发布行采用应用内默认来源版本。
            OldVersion = GameDimensionConst.AppVersionDefault,
            Announcement = string.Empty,
            Description = string.Empty,
            DownloadUrl = input.DownloadUrl,
            Language = language
        };
        await _releaseVersions.InsertAsync(entity);
    }
}
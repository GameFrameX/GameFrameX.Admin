using GameFrameX.Core.Service.Application;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using Microsoft.AspNetCore.Http;
using SqlSugar;

namespace GameFrameX.Core.Middleware;

/// <summary>根据服务端已验签凭证解析应用；请求头和共享玩家身份不能提供应用归属。</summary>
public sealed class ApplicationRuntimeResolver : ITransientDependency
{
    private readonly ISqlSugarClient database;

    public ApplicationRuntimeResolver(ISqlSugarClient database)
    {
        this.database = database;
    }

    public const string VerifiedSignatureKeyItem = "ApplicationRuntime.VerifiedSignatureKey";
    public const string VerifiedMachineApplicationItem = "ApplicationRuntime.VerifiedMachineApplication";

    /// <summary>交叉验证凭证、分包和区服归属；缺少可信来源或不一致时拒绝。</summary>
    public async Task<long> RequireAsync(HttpContext? context, long? packageId = null, long? areaId = null)
    {
        if (context == null)
        {
            throw new BadHttpRequestException("缺少可信应用上下文", StatusCodes.Status403Forbidden);
        }

        long applicationId;
        if (context.Items.TryGetValue(VerifiedMachineApplicationItem, out var machine) && machine is long machineId && machineId > 0)
        {
            applicationId = machineId;
        }
        else
        {
            if (context.Items.TryGetValue(VerifiedSignatureKeyItem, out var verified) && verified is VerifiedSignatureKey proof)
            {
                var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (proof.IsPlayerSession)
                {
                    applicationId = await database.Queryable<SessionKeyEntity>().AnyAsync(k => k.Id == proof.KeyId && k.Kid == proof.Kid
                                                                                                                   && k.ApplicationId == proof.ApplicationId && k.IsEnabled == true && k.IsDeleted == false && k.NotBeforeTime <= now && k.ExpireTime > now)
                        ? proof.ApplicationId
                        : 0;
                }
                else
                {
                    var key = await database.Queryable<AppSignatureKeyEntity>().ClearFilter()
                        .Where(x => x.Id == proof.KeyId && x.ApplicationId == proof.ApplicationId && x.Kid == proof.Kid
                                    && x.IsEnabled == true && x.IsDeleted == false
                                    && (x.NotBeforeTime == null || x.NotBeforeTime <= now)
                                    && (x.ExpireTime == null || x.ExpireTime > now)).FirstAsync();
                    var unique = key != null && await database.Queryable<AppSignatureKeyEntity>().ClearFilter()
                        .CountAsync(x => x.Kid == proof.Kid && x.IsDeleted == false) == 1;
                    applicationId = unique ? proof.ApplicationId : 0;
                }
            }
            else
            {
                throw new BadHttpRequestException("缺少可信应用上下文", StatusCodes.Status403Forbidden);
            }
        }

        if (applicationId <= 0)
        {
            throw new BadHttpRequestException("应用归属不可判定", StatusCodes.Status403Forbidden);
        }

        if (!await database.Queryable<ApplicationEntity>().AnyAsync(x => x.Id == applicationId && x.IsEnabled == true && x.IsDeleted == false))
        {
            throw new BadHttpRequestException("应用归属不可判定", StatusCodes.Status404NotFound);
        }

        if (packageId.HasValue && !await ApplicationResourceQuery.EnabledPackages(database, applicationId).AnyAsync(x => x.Id == packageId.Value))
        {
            throw new BadHttpRequestException("分包归属不一致", StatusCodes.Status404NotFound);
        }

        if (areaId.HasValue && !await ApplicationResourceQuery.EnabledAreas(database, applicationId).AnyAsync(x => x.Id == areaId.Value))
        {
            throw new BadHttpRequestException("区服归属不一致", StatusCodes.Status404NotFound);
        }

        return applicationId;
    }
}
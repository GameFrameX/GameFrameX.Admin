using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Log;

namespace GameFrameX.Application.Audit.Logging;

/// <summary>全局差异审计只显示平台对象变更。</summary>
[PlatformScoped]
[ApiDescriptionSettings(Order = 371)]
public sealed class GlobalLogDiffService : LogDiffService
{
    public GlobalLogDiffService(SqlSugarRepository<SystemLogDiffEntity> platform, SqlSugarRepository<LogDiffEntity> application, CurrentUserContext user)
        : base(platform, application, user)
    {
    }

    protected override bool PlatformAudit => true;
}
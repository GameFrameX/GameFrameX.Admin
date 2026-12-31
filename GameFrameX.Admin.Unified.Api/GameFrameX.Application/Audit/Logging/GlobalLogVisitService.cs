using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Log;

namespace GameFrameX.Application.Audit.Logging;

/// <summary>全局访问审计的事件范围由入口固定。</summary>
[PlatformScoped]
[ApiDescriptionSettings(Order = 341)]
public sealed class GlobalLogVisitService : LogVisitService
{
    public GlobalLogVisitService(SqlSugarRepository<SystemLogVisitEntity> platform, SqlSugarRepository<LogVisitEntity> application, CurrentUserContext user)
        : base(platform, application, user)
    {
    }

    protected override bool PlatformAudit => true;
}
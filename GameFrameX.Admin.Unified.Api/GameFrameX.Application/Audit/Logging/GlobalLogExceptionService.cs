using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Log;

namespace GameFrameX.Application.Audit.Logging;

/// <summary>全局异常审计不包含未知归属或应用异常。</summary>
[PlatformScoped]
[ApiDescriptionSettings(Order = 351)]
public sealed class GlobalLogExceptionService : LogExceptionService
{
    public GlobalLogExceptionService(SqlSugarRepository<SystemLogExceptionEntity> platform, SqlSugarRepository<LogExceptionEntity> application, CurrentUserContext user)
        : base(platform, application, user)
    {
    }

    protected override bool PlatformAudit => true;
}
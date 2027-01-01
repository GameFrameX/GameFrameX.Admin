using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Log;

namespace GameFrameX.Application.Audit.Logging;

/// <summary>全局操作审计只读取明确归类的平台事件，与应用入口独立授权。</summary>
public sealed class GlobalLogOperationService : LogOperationService, ITransientDependency
{
    public GlobalLogOperationService(SqlSugarRepository<SystemLogOperationEntity> platform, SqlSugarRepository<LogOperationEntity> application, CurrentUserContext user)
        : base(platform, application, user)
    {
    }

    protected override bool PlatformAudit => true;
}
using GameFrameX.Entity.Enum;

namespace GameFrameX.Application.Platform.Job;

/// <summary>平台作业只能选择服务端已知实现；脚本与任意 HTTP 配置不能证明应用边界。</summary>
internal static class PlatformJobTypes
{
    private static readonly (Type Type, string? AssemblyName)[] Types =
    {
        Entry(typeof(GameFrameX.Core.Job.LogJob)),
        Entry(typeof(GameFrameX.Core.Job.OnlineUserJob)),
        Entry(typeof(GameFrameX.Application.Audit.Retention.AuditRetentionJob)),
        Entry(typeof(GameHomeOnlineSampleJob)),
        Entry(typeof(GameTimeJobDispatchJob)),
    };

    private static (Type, string?) Entry(Type type) => (type, type.Assembly.GetName().Name);

    internal static bool Contains(Type? type)
    {
        foreach (var entry in Types)
            if (entry.Type == type) return true;
        return false;
    }

    internal static Type? Resolve(string? jobType, string? assemblyName)
    {
        foreach (var type in Types)
            if (type.Type.FullName == jobType && type.AssemblyName == assemblyName)
                return type.Type;
        return null;
    }

    internal static Type? Resolve(SystemJobDetailEntity job) =>
        job.JobScope == "Platform" && job.ApplicationId == null
        && job.CreateType == JobCreateTypeEnum.BuiltIn && string.IsNullOrWhiteSpace(job.ScriptCode)
            ? Resolve(job.JobType, job.AssemblyName) : null;
}

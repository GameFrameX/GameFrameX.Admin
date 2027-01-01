using GameFrameX.Entity.Enum;

namespace GameFrameX.Application.Platform.Job;

/// <summary>平台作业只能选择服务端已知实现；脚本与任意 HTTP 配置不能证明应用边界。</summary>
internal static class PlatformJobTypes
{
    /// <summary>内置作业实现及其受信任程序集。</summary>
    private sealed record PlatformJobTypeEntry(Type Type, string? AssemblyName);

    private static readonly PlatformJobTypeEntry[] Types =
    {
        Entry(typeof(LogJob)),
        Entry(typeof(OnlineUserJob)),
        Entry(typeof(Audit.Retention.AuditRetentionJob)),
        Entry(typeof(GameHomeOnlineSampleJob)),
        Entry(typeof(GameTimeJobDispatchJob))
    };

    private static PlatformJobTypeEntry Entry(Type type)
    {
        return new PlatformJobTypeEntry(type, type.Assembly.GetName().Name);
    }

    internal static bool Contains(Type? type)
    {
        foreach (var entry in Types)
        {
            if (entry.Type == type)
            {
                return true;
            }
        }

        return false;
    }

    internal static Type? Resolve(string? jobType, string? assemblyName)
    {
        foreach (var type in Types)
        {
            if (type.Type.FullName == jobType && type.AssemblyName == assemblyName)
            {
                return type.Type;
            }
        }

        return null;
    }

    internal static Type? Resolve(SystemJobDetailEntity job)
    {
        return job.JobScope == "Platform" && job.ApplicationId == null
                                          && job.CreateType == JobCreateTypeEnum.BuiltIn && string.IsNullOrWhiteSpace(job.ScriptCode)
            ? Resolve(job.JobType, job.AssemblyName)
            : null;
    }
}
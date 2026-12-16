namespace GameFrameX.Core.Authorization;

/// <summary>
/// 已授权作用域的类型化访问入口。请求期授权与业务复核成功后经此写入当前请求的作用域标记，
/// 审计日志与差异日志等既有消费者仍按原字段与原语义读取；失败路径不写入任何成功标记。
/// <para>同一请求内的多步操作各自重新判定：应用写入复核允许被后续同应用的再次复核刷新应用号，
/// 但沿用首次判定的来源模块，避免内层复核把审计归属改写成另一动作。</para>
/// </summary>
public static class AuthorizedScopeContext
{
    private const string ApplicationIdItemKey = "AuthorizedApplicationId";

    private const string SourceModuleItemKey = "AuthorizedSourceModule";

    private const string PlatformActionItemKey = "AuthorizedPlatformAction";

    /// <summary>
    /// 标记当前请求已获准在指定应用内执行动作，并记录来源模块；同时清除平台标记。两个字段都覆盖写入。
    /// </summary>
    /// <param name="context">当前 HTTP 上下文。</param>
    /// <param name="applicationId">已通过授权的目标应用。</param>
    /// <param name="sourceModule">来源模块，供审计与差异日志归属。</param>
    public static void MarkApplication(HttpContext context, long applicationId, string sourceModule)
    {
        context.Items[ApplicationIdItemKey] = applicationId;
        context.Items[SourceModuleItemKey] = sourceModule;
        context.Items.Remove(PlatformActionItemKey);
    }

    /// <summary>
    /// 标记当前请求已获准在指定应用内执行动作：应用号覆盖写入，来源模块只在尚未记录时写入，沿用首次判定的来源；
    /// 同时清除平台标记。
    /// </summary>
    /// <param name="context">当前 HTTP 上下文。</param>
    /// <param name="applicationId">已通过授权的目标应用。</param>
    /// <param name="sourceModule">来源模块；已存在时不覆盖。</param>
    public static void MarkApplicationKeepingSource(HttpContext context, long applicationId, string sourceModule)
    {
        context.Items[ApplicationIdItemKey] = applicationId;
        context.Items.TryAdd(SourceModuleItemKey, sourceModule);
        context.Items.Remove(PlatformActionItemKey);
    }

    /// <summary>
    /// 标记当前请求已获准执行平台级动作；同时清除应用标记，平台事件不得携带应用归属。
    /// </summary>
    /// <param name="context">当前 HTTP 上下文。</param>
    public static void MarkPlatform(HttpContext context)
    {
        context.Items[PlatformActionItemKey] = true;
        context.Items.Remove(ApplicationIdItemKey);
        context.Items.Remove(SourceModuleItemKey);
    }

    /// <summary>
    /// 读取当前请求的应用归属与来源模块；未标记时返回 false。
    /// </summary>
    public static bool TryGetApplication(HttpContext? context, out long applicationId, out string? sourceModule)
    {
        applicationId = 0;
        sourceModule = null;
        if (context?.Items[ApplicationIdItemKey] is not long marked)
        {
            return false;
        }

        applicationId = marked;
        sourceModule = context.Items[SourceModuleItemKey] as string;
        return true;
    }

    /// <summary>
    /// 当前请求是否已获准执行平台级动作。
    /// </summary>
    public static bool IsPlatform(HttpContext? context)
    {
        return context?.Items[PlatformActionItemKey] is true;
    }
}

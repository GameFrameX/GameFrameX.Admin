namespace GameFrameX.Core.Authorization;

/// <summary>
/// 绑定行读取策略。软删绑定是否计入取决于各入口的既有查询写法，差异以具名策略保留并由差异用例固定。
/// </summary>
public enum BindingRowPolicy
{
    /// <summary>只统计未软删的绑定，显式过滤而不依赖全局过滤器，普通账号与超管结果一致（写前复核沿用）。</summary>
    ExcludeSoftDeleted = 0,

    /// <summary>绑定的软删状态交给全局查询过滤器：普通账号看不到软删绑定，超管请求不挂过滤器时照常计入（读取复核与运营读取沿用）。</summary>
    DeferToQueryFilter = 1,

    /// <summary>绑定与其菜单均须有效，在读取处即排除停用或软删的按钮（混合资源读取沿用）。</summary>
    RequireLiveMenu = 2,
}

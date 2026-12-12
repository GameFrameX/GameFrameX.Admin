using GameFrameX.Application.ServerCenter;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Application.Dashboard.GameHome;

/// <summary>
/// 指定应用的在线人数聚合器
/// <para>「启用且配置管理地址的区服，按 Control 能力前缀调用 GetOnlinePlayer 求和」逻辑的唯一实现，
/// 供 <c>GameHomeService</c>（实时读数）与 <c>GameHomeOnlineSampleJob</c>（采样落表）复用，
/// 语义继承 ：区服不可达 / 未配置 ControlApiPrefix 时按 0 计。</para>
/// </summary>
public static class GameHomeOnlineCounter
{
    /// <summary>
    /// 按指定应用的有效区服聚合在线人数。调用者负责在读取前完成应用和来源动作授权。
    /// </summary>
    /// <param name="mainDb">主库业务连接。</param>
    /// <param name="httpClientFactory">HTTP 客户端工厂。</param>
    /// <param name="applicationId">已确认的目标应用 / Authorized target application</param>
    /// <returns>启用区服在线人数之和。</returns>
    public static async Task<int> GetTotalOnlineAsync(ISqlSugarClient mainDb, IHttpClientFactory httpClientFactory, long applicationId)
    {
        var areas = await mainDb.Queryable<Entity.Business.Game.GameAreaEntity>()
                                  // 系统采样与实时读取都必须明确应用，不保留全库聚合入口。
                                  .Where(u => u.ApplicationId == applicationId)
                                  .Where(u => u.IsDeleted == false)
                                  .Where(u => u.IsEnabled == true && u.HttpManageUrl != null && u.HttpManageUrl != "")
                                  .ToListAsync();

        if (areas == null || areas.Count == 0)
        {
            // ponytail: 首页只需要在线人数摘要；无可用区服时降级为 0。
            return 0;
        }

        var client = httpClientFactory.CreateClient();
        var total = 0;
        foreach (var area in areas)
        {
            total += await GetAreaOnlineAsync(client, area);
        }

        return total;
    }

    /// <summary>
    /// 查询单个区服在线人数。Control 能力前缀为空（构造器抛异常）或调用异常时降级为 0，
    /// 与历史「全局地址缺失 / 游戏服不可达降级 0」语义一致（来源 change）。
    /// </summary>
    private static async Task<int> GetAreaOnlineAsync(HttpClient client, Entity.Business.Game.GameAreaEntity area)
    {
        string url;
        try
        {
            url = GameServerEndpointUrlBuilder.Build(area, GameServerEndpointKindEnum.Control, "GetOnlinePlayer");
        }
        catch (InvalidOperationException)
        {
            // 区服未配置 ControlApiPrefix：跳过该区服，按 0 计（运维配 ControlApiPrefix=game/api 即恢复）。
            return 0;
        }

        try
        {
            var response = await client.GetAsync(url);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadAsStringAsync();
            return int.TryParse(body?.Trim(), out var n) ? n : 0;
        }
        catch (HttpRequestException)
        {
            // ponytail: 游戏服不可达时降级为 0，后续多区服状态页应展示逐服错误。
            return 0;
        }
    }
}

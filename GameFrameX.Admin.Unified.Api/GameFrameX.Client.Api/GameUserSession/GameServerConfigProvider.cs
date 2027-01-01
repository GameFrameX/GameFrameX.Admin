using GameFrameX.Entity.Business.Game.ServerConfig;

namespace GameFrameX.Client.Api.GameUserSession;

/// <summary>
/// 登录配置差异下发内容源，读取主库启用配置，同键按主键降序确定唯一生效记录。
/// </summary>
public static class GameServerConfigProvider
{
    /// <summary>登录配置下发使用的内容版本号及配置原文。</summary>
    public sealed record EffectiveConfig(string Md5, string Config);

    /// <summary>
    /// 加载生效配置行（键 → 内容版本号与配置 JSON 原文）。
    /// </summary>
    public static async Task<Dictionary<string, EffectiveConfig>> LoadEffectiveAsync(SqlSugarRepository<GameAppServerConfigEntity> repository, long applicationId)
    {
        if (applicationId <= 0)
        {
            throw new InvalidOperationException("登录配置缺少可信应用归属");
        }

        var rows = await repository.GetListAsync(u => u.ApplicationId == applicationId && u.Enabled);
        var effective = new Dictionary<string, EffectiveConfig>(StringComparer.Ordinal);
        foreach (var row in rows.OrderByDescending(u => u.Id))
        {
            effective.TryAdd(row.Key, new EffectiveConfig(row.Md5, row.Config));
        }

        return effective;
    }
}
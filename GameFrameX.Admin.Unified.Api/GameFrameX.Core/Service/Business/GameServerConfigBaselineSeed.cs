using System.Reflection;
using System.Text.Json;
using GameFrameX.Entity.Business.Game.ServerConfig;

namespace GameFrameX.Core.Service.Business;

/// <summary>
/// 游戏运营配置出厂基线行工厂。
/// <para>单一事实源为嵌入资源 GameServerConfigs.json（原厂实测 10 键 + 原厂 md5），
/// 供两条种子渠道共享：建库种子（DefaultDatabaseSeeder，自动推导连接的库 EnableInitSeed=false
/// 时 ISqlSugarEntitySeedData 渠道不生效，故走本工厂）与框架种子（GameAppServerConfigSeedData 薄壳）。</para>
/// <para>md5 沿用原厂值不重算——拉过原厂配置的老客户端 md5 自洽不重传；行 Id 用固定基数保证跨环境稳定。</para>
/// </summary>
public static class GameServerConfigBaselineSeed
{
    private const string ResourceName = "GameFrameX.Core.SeedData.Client.GameServerConfigs.json";
    private const long IdBase = 31920000000000;
    private const long SeedTime = 1745700000;

    /// <summary>
    /// 构建全部出厂基线行（主库默认配置）
    /// </summary>
    public static List<GameAppServerConfigEntity> BuildRows()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using (var stream = assembly.GetManifestResourceStream(ResourceName))
        {
            if (stream == null)
            {
                throw new InvalidOperationException("嵌入资源缺失：" + ResourceName);
            }

            using (var document = JsonDocument.Parse(stream))
            {
                var records = new List<GameAppServerConfigEntity>();
                var index = 0;
                foreach (var property in document.RootElement.EnumerateObject())
                {
                    var entry = property.Value;
                    records.Add(new GameAppServerConfigEntity
                    {
                        Key = property.Name,
                        Config = entry.GetProperty(ServerConfigurationFields.Config).GetRawText(),
                        Md5 = entry.GetProperty(ServerConfigurationFields.Md5).GetString() ?? string.Empty,
                        Enabled = true,
                        Description = "原厂出厂基线（种子）",
                        CreatedTime = SeedTime,
                        UpdateTime = SeedTime,
                        Id = IdBase + index,
                    });
                    index++;
                }

                return records;
            }
        }
    }
}

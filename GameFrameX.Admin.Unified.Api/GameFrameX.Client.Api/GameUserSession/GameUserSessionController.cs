using GameFrameX.Foundation.Json;
using System.Globalization;
using GameFrameX.Client.Api.GameUserSession.Models;
using GameFrameX.Client.Api.GameUserSession.Dto;
using GameFrameX.Client.Api.Services;
using GameFrameX.Core.Service;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game.ServerConfig;

namespace GameFrameX.Client.Api.GameUserSession;

/// <summary>
/// 游戏玩家登录会话控制器（登录控制面：LoginAsync 自建，承接原 BLLogin）
/// <para>路由：POST /api/GameUserSession/{Action}（继承 BaseController 基类路由）。</para>
/// <para>签名证明应用归属，Bearer 证明本人身份；正文 UserId 仅作一致性校验。</para>
/// </summary>
public class GameUserSessionController : BaseController
{
    /// <summary>
    /// 最低客户端版本（ponytail: "0.0.0" 恒放行起步，管理面配置化留 P1；
    /// LauncherOptions 类注释禁止业务配置回流，故用常量承载）
    /// </summary>
    internal const string MinClientVersion = "0.0.0";

    private const long HeartBeatIntervalDefault = 60;
    private const long HeartBeatIntervalIdleDefault = 300;

    /// <summary>
    /// 会话 id 序号（同毫秒并发登录不撞）
    /// </summary>
    private static long _sessionSeq;

    private readonly Repository<GameUserArchiveEntity> _archiveRepository;
    private readonly Repository<GameUserEntity> _userRepository;
    private readonly Repository<GameOrderEntity> _orderRepository;
    private readonly Repository<GameAppServerConfigEntity> _serverConfigRepository;

    /// <summary>
    ///
    /// </summary>
    /// <param name="archiveRepository">玩家存档仓储（存档行 + P0-2 会话列）</param>
    /// <param name="userRepository">玩家账号仓储（注销判定）</param>
    /// <param name="orderRepository">支付订单仓储（累计充值汇总）</param>
    /// <param name="serverConfigRepository">游戏运营配置主库仓储</param>
    public GameUserSessionController(Repository<GameUserArchiveEntity> archiveRepository,
        Repository<GameUserEntity> userRepository,
        Repository<GameOrderEntity> orderRepository,
        Repository<GameAppServerConfigEntity> serverConfigRepository)
    {
        _archiveRepository = archiveRepository;
        _userRepository = userRepository;
        _orderRepository = orderRepository;
        _serverConfigRepository = serverConfigRepository;
    }

    /// <summary>
    /// 登录（28 字段四态去向见 change.md）。
    /// <para>P0-3 保留：rcode=1 版本过低 / rcode=2 账号注销（AccountNoticeWindow 消费）。
    /// 其余空缺省字段按"空安全"约定下发（0 / "" / 空数组）。</para>
    /// <para>config 走 差异下发（原 P0-1 回显法升级）：种子内容源 10 键，上行 md5
    /// 相等只回 {md5}，不等/缺失回 {md5, config}（对齐原厂 BLLogin 增量同步语义）。</para>
    /// </summary>
    /// <param name="request"></param>
    /// <returns></returns>
    [HttpPost]
    public async Task<HttpJsonResultData<GameUserSessionLoginResponse>> Login([FromBody] GameUserSessionLoginRequest request)
    {
        var applicationId = await new GameFrameX.Core.Middleware.ApplicationRuntimeResolver(_userRepository.Context).RequireAsync(HttpContext);
        var authorization = Request.Headers.Authorization.ToString();
        var token = authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? authorization[7..] : string.Empty;
        var identity = await HttpContext.RequestServices.GetRequiredService<GameFrameX.Client.Api.Services.Auth.ClientApiTokenIssuer>().ValidateAsync(token);
        if (!identity.IsValid || identity.UserId != request.UserId || (identity.ApplicationId != 0 && identity.ApplicationId != applicationId))
            { throw new BadHttpRequestException("授权无效", 403); }
        // 已注销账号保留旧协议拒绝码，不签发会话、不创建应用档案。
        var user = await _userRepository.GetFirstAsync(x => x.Id == request.UserId);
        if (user != null && user.Status == GameUserStatus.Deleted)
        {
            return HttpJsonResultData<GameUserSessionLoginResponse>.Success(new GameUserSessionLoginResponse
            {
                Rcode = 2,
                LogoutTime = user.DeletedTime ?? 0,
                RequestId = request.RequestId,
            });
        }
        // 档案建联与存档会话标记一起提交；配置读取等后续失败时不留下半完成登录。同一账号并发首次建档由档案唯一索引仲裁，冲突时回滚重试。
        return await OptimisticRetry.ExecuteAsync(async () =>
        {
            await _userRepository.Context.Ado.BeginTranAsync();
            try
            {
            await new GameFrameX.Core.Middleware.ApplicationPlayerProfileService(_userRepository.Context).EnsureAsync(applicationId, request.UserId);

            // 版本过低：保留客户端拒绝码，不建立存档会话。
            if (IsClientVersionTooLow(request.Version, MinClientVersion))
            {
                var rejected = HttpJsonResultData<GameUserSessionLoginResponse>.Success(new GameUserSessionLoginResponse
                {
                    Rcode = 1,
                    RequestId = request.RequestId,
                });
                await _userRepository.Context.Ado.CommitTranAsync();
                return rejected;
            }

            // 存档链路负责建行；已有存档只更新本应用会话标记。
            var archive = await _archiveRepository.GetFirstAsync(x => x.ApplicationId == applicationId && x.UserId == request.UserId);
            var lastSyncTime = 0L;
            var installationId = string.Empty;
            var updateDeviceModel = string.Empty;
            var session = CreateSessionId();
            if (archive != null)
            {
                lastSyncTime = archive.SyncTime;
                installationId = archive.InstallationId;
                updateDeviceModel = archive.DeviceModel;
                archive.SessionId = session;
                archive.SessionDeviceModel = request.DeviceModel;
                await _archiveRepository.UpdateAsync(archive);
            }

            // 累计充值仅统计当前应用已到账的订单。
            var accountId = request.UserId.ToString(CultureInfo.InvariantCulture);
            var orders = await _orderRepository.GetListAsync(x => x.ApplicationId == applicationId && x.AccountId == accountId && x.Status >= OrderStatusEnum.Shipped);
            var totalPay = orders.Sum(x => (long)x.Amount);

            var result = HttpJsonResultData<GameUserSessionLoginResponse>.Success(new GameUserSessionLoginResponse
            {
                Rcode = 0,
                Config = await BuildConfigAsync(request.ConfigEntries, applicationId),
                LastSyncTime = lastSyncTime,
                ServerTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                TotalPay = totalPay,
                RequestId = request.RequestId,
                InstallationId = installationId,
                UpdateDeviceModel = updateDeviceModel,
                Session = session,
                HeartBeatInterval = HeartBeatIntervalDefault,
                HeartBeatIntervalIdle = HeartBeatIntervalIdleDefault,
            });
            await _userRepository.Context.Ado.CommitTranAsync();
            return result;
            }
            catch
            {
                await _userRepository.Context.Ado.RollbackTranAsync();
                throw;
            }
        }, failure => GamePlayerOrder.Services.PurchaseOrderService.IsUniqueViolation(failure)
                       || failure.GetBaseException() is Npgsql.PostgresException { SqlState: "25P02" });
    }

    /// <summary>
    /// 客户端版本是否过低（语义化版本比较；客户端版本解析失败放行——不拦游客，min 解析失败同放行）
    /// </summary>
    internal static bool IsClientVersionTooLow(string clientVersion, string minVersion)
    {
        if (Version.TryParse(minVersion, out var min) == false)
        {
            return false;
        }

        if (Version.TryParse(clientVersion, out var version) == false)
        {
            return false;
        }

        return version < min;
    }

    /// <summary>
    /// 配置差异下发：对齐原厂登录语义，
    /// 上行 md5 与服务端 md5 相等 → 只回 {"md5"}（客户端不写不删不重启，省流量）；
    /// 不等或上行缺失 → 回 {"md5","config"}（客户端整体覆盖）；
    /// 上行有但服务端没有的键不回显（客户端删除本地该键，与原厂「无内容不下发」一致）。
    /// <para>主库启用配置按键下发，运营管理面保存时自动重算内容版本号。</para>
    /// <para>"md5"/"config" 为协议小写键（客户端 ConfigModel 按 value.md5 / value.config 读取）。</para>
    /// </summary>
    private async Task<string> BuildConfigAsync(List<Models.GameUserSessionConfigEntry>? entries, long applicationId)
    {
        var uploaded = new Dictionary<string, string>();
        if (entries != null)
        {
            foreach (var entry in entries)
            {
                uploaded[entry.ConfigKey] = entry.ConfigMd5 ?? string.Empty;
            }
        }

        var effective = await GameServerConfigProvider.LoadEffectiveAsync(_serverConfigRepository, applicationId);
        var config = new Dictionary<string, object>(effective.Count);
        foreach (var pair in effective)
        {
            if (uploaded.TryGetValue(pair.Key, out var clientMd5) && clientMd5 == pair.Value.Md5)
            {
                config[pair.Key] = new Dictionary<string, string> { [GameFrameX.Core.Service.Business.ServerConfigurationFields.Md5] = pair.Value.Md5, };
            }
            else
            {
                config[pair.Key] = new Dictionary<string, object>
                {
                    [GameFrameX.Core.Service.Business.ServerConfigurationFields.Md5] = pair.Value.Md5,
                    [GameFrameX.Core.Service.Business.ServerConfigurationFields.Config] = System.Text.Json.JsonDocument.Parse(pair.Value.Config).RootElement.Clone(),
                };
            }
        }

        return JsonHelper.Serialize(config, System.Text.Json.JsonSerializerOptions.Default);
    }

    private static long CreateSessionId()
    {
        return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000 + Interlocked.Increment(ref _sessionSeq);
    }
}

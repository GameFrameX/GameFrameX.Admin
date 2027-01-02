using GameFrameX.Core.Logging;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Client.Api.GamePlayer.Dto;
using System.Security.Claims;
using System.Globalization;
using System.Text.Json;
using GameFrameX.Application.ServerCenter;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.Services.ClientApiOptions;
using GameFrameX.Client.Api.Services.GameLoginTicket;
using GameFrameX.Core.Middleware;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Enum;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePlayer.Services;

/// <summary>
/// 仅使用账号凭证中的归属。游戏服先持久化角色，Admin 再登记其返回的编号。
/// 角色详情与改名沿用同一会话体系：改名先经游戏服明确接受（回执判据见 <see cref="JudgeRenameReceipt"/>），
/// 再以调用游戏服之前读到的行版本为前置条件登记本地名称；对端缺命令、回执不满足契约或本地版本已变都明确报错且本地不变。
/// 同角色改名在进程内按角色串行以缩小乱序窗口，多实例一致性只依赖行版本前置条件。
/// </summary>
public sealed class GamePlayerSessionService
{
    private const string RegistrationAction = "game_player_register";
    private const string LoginUse = "game_player_login";
    private const string ScopeClaim = "loginScope";
    private const string AreaClaim = "areaId";
    private const string PlayerClaim = "playerId";

    /// <summary>改名命令沿用旧版 ClientDispatch 线格式；游戏服没有该命令时按失败处理。</summary>
    private const string ChangeNameAction = "req_player_change_name";

    /// <summary>与 <c>GamePlayerEntity.Name</c> 列长度一致。</summary>
    private const int NameMaxLength = EntityStringLength.Length256;

    /// <summary>同角色改名的进程内串行槽数（2 的幂，按角色 Id 取模）；只缩小乱序窗口，不替代行版本前置条件。</summary>
    private const int RenameGateCount = 64;

    private static readonly SemaphoreSlim[] RenameGates = Enumerable.Range(0, RenameGateCount).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    /// <summary>回执信封成功码（Foundation <c>HttpJsonResultConstants.SuccessCode</c>，该常量类为 internal，此处按契约固定）。</summary>
    private const int EnvelopeSuccessCode = 0;

    /// <summary>回执信封固定键（<c>HttpJsonResultData&lt;T&gt;</c> 的 <c>JsonPropertyName</c>）。</summary>
    private const string EnvelopeCode = "code";

    private const string EnvelopeData = "data";

    /// <summary>回执对象固定键 <c>Name</c>（旧版 ClientDispatch 改名回执 <c>PlayerChangeNameResponse</c>，PascalCase）。</summary>
    private const string ReceiptName = "Name";

    private readonly GameSessionLogin accounts;
    private readonly ISqlSugarClient database;
    private readonly IHttpClientFactory clients;
    private readonly IGameLoginTicketKeyResolver keys;

    public GamePlayerSessionService(GameSessionLogin accounts, ISqlSugarClient database,
        IHttpClientFactory clients, IGameLoginTicketKeyResolver keys)
    {
        this.accounts = accounts;
        this.database = database;
        this.clients = clients;
        this.keys = keys;
    }

    private sealed record RegistrationResponse(string AccountId, string PlayerId, string AreaId, string RequestId);

    /// <summary>改名命令请求线格式（PascalCase，沿用旧版 {PlayerId, Name}）。</summary>
    private sealed record PlayerChangeNameRequest(long PlayerId, string Name);

    private enum Operation
    {
        List,
        Register,
        Login,
        Get,
        ChangeName
    }

    private enum RenameOutcome
    {
        Renamed,
        RemoteRejected,
        VersionConflict
    }

    /// <summary>
    /// 改名回执（ClientDispatch <c>req_player_change_name</c> 的 HTTP 2xx 正文）判定结果。只有 <see cref="Accepted"/> 允许登记本地名称，
    /// 其余一律按「游戏服未接受」处理（503，本地不变）。
    /// </summary>
    internal enum RenameReceiptVerdict
    {
        Accepted,

        /// <summary>正文为空或仅空白。</summary>
        EmptyBody,

        /// <summary>正文不是合法 JSON。</summary>
        Unparsable,

        /// <summary>根不是对象，或 <c>code</c> 缺失 / null / 非整数。</summary>
        EnvelopeInvalid,

        /// <summary><c>code</c> 为非 0 整数。</summary>
        CodeNotSuccess,

        /// <summary>
        /// <c>data</c> 缺失、null / 布尔 / 数字 / 数组 / 空字符串，字符串内容不是 JSON 对象，
        /// 或对象缺 <c>Name</c>、<c>Name</c> 不是非空字符串。
        /// </summary>
        DataInvalid,

        /// <summary>回执 <c>Name</c> 与请求名不相符：对端可能以别名完成改名，本地不登记，需人工核对。</summary>
        NameMismatch
    }

    internal Task<IResult> ListAsync(HttpContext context, GamePlayerRequest request)
    {
        return AuthorizeAsync(context, Operation.List, request.PackageId, request.Channel, request.PlayerId, null);
    }

    internal Task<IResult> RegisterAsync(HttpContext context, GamePlayerRequest request)
    {
        return AuthorizeAsync(context, Operation.Register, request.PackageId, request.Channel, request.PlayerId, null);
    }

    internal Task<IResult> LoginAsync(HttpContext context, GamePlayerRequest request)
    {
        return AuthorizeAsync(context, Operation.Login, request.PackageId, request.Channel, request.PlayerId, null);
    }

    internal Task<IResult> GetAsync(HttpContext context, GamePlayerRequest request)
    {
        return AuthorizeAsync(context, Operation.Get, request.PackageId, request.Channel, request.PlayerId, null);
    }

    internal Task<IResult> ChangeNameAsync(HttpContext context, GamePlayerChangeNameRequest request)
    {
        return AuthorizeAsync(context, Operation.ChangeName, request.PackageId, request.Channel, request.PlayerId, request.Name);
    }

    private Task<IResult> AuthorizeAsync(HttpContext context, Operation operation, long packageId, string channel,
        long? playerId, string? name)
    {
        return accounts.AuthorizePlayerAsync(context, packageId, channel,
            (identity, scope) => ExecuteAsync(identity, scope, operation, playerId, name, context));
    }

    private async Task<IResult> ExecuteAsync(GameLoginIdentityEntity identity, string scope, Operation operation, long? requested,
        string? name, HttpContext context)
    {
        ClientRequestTrace.Current?.Step("校验角色操作参数");
        if (!ValidSelection(operation, requested))
        {
            return ClientApiEnvelope.BadRequest();
        }

        var newName = operation == Operation.ChangeName ? name?.Trim() : null;
        if (operation == Operation.ChangeName && (string.IsNullOrEmpty(newName) || newName.Length > NameMaxLength))
        {
            return ClientApiEnvelope.BadRequest();
        }

        if (operation != Operation.ChangeName)
        {
            return await ExecuteCoreAsync(identity, scope, operation, requested, newName, context);
        }

        // 同角色改名在进程内串行：在读角色快照之前取槽，使行版本前置条件建立在同一串行序列之内。
        // 只缩小窗口；多实例或绕过本进程的写入仍由 SaveNameAsync 的行版本前置条件兜底。
        var gate = RenameGates[(int)(requested!.Value & (RenameGateCount - 1))];
        ClientRequestTrace.Current?.Step("等待角色改名锁");
        await gate.WaitAsync(context.RequestAborted);
        try
        {
            return await ExecuteCoreAsync(identity, scope, operation, requested, newName, context);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<IResult> ExecuteCoreAsync(GameLoginIdentityEntity identity, string scope, Operation operation, long? requested,
        string? newName, HttpContext context)
    {
        var account = identity.UserId;
        var application = identity.ApplicationId;
        ClientRequestTrace.Current?.Step("解析登录区服");
        var areaId = await GameFrameX.Core.Service.Application.ApplicationResourceQuery.LoginAreaAsync(database, application, identity.PackageId);
        if (areaId <= 0)
        {
            return ClientApiEnvelope.Unavailable();
        }

        ClientRequestTrace.Current?.Step("校验区服应用归属");
        await new ApplicationRuntimeResolver(database).RequireAsync(context, identity.PackageId, areaId);
        ClientRequestTrace.Current?.Step("查询区服状态");
        var area = await database.Queryable<GameAreaEntity>().SingleAsync(row => row.Id == areaId && row.ApplicationId == application);
        if (area == null || area.ServerStatus != GameServerStatus.Online)
        {
            return ClientApiEnvelope.Unavailable();
        }

        // 单分包固定区服。停用、删除或仅有其他区角色时禁止把不可用误判为首次注册。
        ClientRequestTrace.Current?.Step("查询账号角色");
        var players = await database.Queryable<GamePlayerEntity>().ClearFilter()
            .Where(row => row.UserId == account && SqlFunc.Subqueryable<GameAreaEntity>()
                .Where(server => server.Id == row.AreaId && server.ApplicationId == application).Any())
            .OrderBy(row => row.Id).ToListAsync();
        var available = players.Where(row => row.AreaId == areaId && row.IsEnabled == true && row.IsDeleted == false && row.Id > 0).ToArray();
        ClientRequestTrace.Current?.Write($"角色数={players.Count} 可用数={available.Length}");
        if (players.Count != 0 && available.Length == 0)
        {
            return ClientApiEnvelope.Rejected(StatusCodes.Status409Conflict, GamePlayerErrorCode.PlayerBanned);
        }

        if (operation == Operation.List)
        {
            return ClientApiEnvelope.Success(new GamePlayerListResponse(account.ToString(), areaId.ToString(),
                available.Select(player => player.Id.ToString()).ToArray()));
        }

        if (operation == Operation.Register)
        {
            var player = available.FirstOrDefault() ?? await RegisterAsync(identity, scope, area, context.RequestAborted);
            if (player == null)
            {
                return ClientApiEnvelope.Rejected(StatusCodes.Status409Conflict, CommonErrorCode.ConcurrencyConflict);
            }

            return ClientApiEnvelope.Success(new GamePlayerRegistrationResponse(account.ToString(), areaId.ToString(), player.Id.ToString()));
        }

        if (operation == Operation.Get)
        {
            // 不指定角色时返回本人全部可登录角色；指定时只返回该角色，不在可登录集合一律 403。
            if (!requested.HasValue)
            {
                return ClientApiEnvelope.Success(new GamePlayerDetailResponse(account.ToString(), areaId.ToString(),
                    available.Select(player => Detail(player)).ToArray()));
            }

            var visible = available.SingleOrDefault(row => row.Id == requested);
            return visible == null ? ClientApiEnvelope.Forbidden() : DetailResult(account, areaId, visible);
        }

        var selected = available.SingleOrDefault(row => row.Id == requested);
        if (selected == null)
        {
            return ClientApiEnvelope.Forbidden();
        }

        ClientRequestTrace.Current?.Step("检查角色处罚");
        if (await IsBannedAsync(application, areaId, selected.Id, DateTimeOffset.UtcNow.ToUnixTimeSeconds()))
        {
            return ClientApiEnvelope.Rejected(StatusCodes.Status403Forbidden, GamePlayerErrorCode.PlayerBanned);
        }

        if (operation == Operation.ChangeName)
        {
            ClientRequestTrace.Current?.Step("准备改名请求");
            var outcome = await RenameAsync(area, selected, newName!, context.RequestAborted);
            ClientRequestTrace.Current?.Write($"改名结果={outcome}");
            if (outcome == RenameOutcome.VersionConflict)
            {
                return ClientApiEnvelope.Rejected(StatusCodes.Status409Conflict, CommonErrorCode.ConcurrencyConflict);
            }

            return outcome == RenameOutcome.Renamed ? DetailResult(account, areaId, selected) : ClientApiEnvelope.Unavailable();
        }

        ClientRequestTrace.Current?.Step("签发角色登录票据");
        var token = await SignAsync(identity, scope, areaId, selected.Id, Guid.NewGuid().ToString("N"));
        return ClientApiEnvelope.Success(new GamePlayerLoginResponse(account.ToString(), areaId.ToString(), selected.Id.ToString(), token));
    }

    /// <summary>Login / ChangeName 必须指定角色，Get 可选，List / Register 不得指定。</summary>
    private static bool ValidSelection(Operation operation, long? requested)
    {
        if (operation is Operation.Login or Operation.ChangeName)
        {
            return requested is > 0;
        }

        if (operation == Operation.Get)
        {
            return requested is null or > 0;
        }

        return requested is null;
    }

    private static IResult DetailResult(long account, long areaId, GamePlayerEntity player)
    {
        return ClientApiEnvelope.Success(new GamePlayerDetailResponse(account.ToString(), areaId.ToString(), new[] { Detail(player) }));
    }

    private static GamePlayerDetailItemResponse Detail(GamePlayerEntity player)
    {
        return new GamePlayerDetailItemResponse(player.Id.ToString(), player.Name, player.Level, player.State, player.Avatar, player.AvatarFrame, player.Gender,
            player.CurrentLevelConfigId, Decimal(player.CurrentExp), player.IsSandbox, player.LastLoginTime.ToString(), Decimal(player.OnlineTime));
    }

    private static string? Decimal(long? value)
    {
        return value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : null;
    }

    private static string? Decimal(ulong? value)
    {
        return value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : null;
    }

    /// <summary>角色处罚同时限定应用和区服；命中 Ban 或 RestrictLogin 即阻断登录与改名。</summary>
    private async Task<bool> IsBannedAsync(long application, long areaId, long player, long now)
    {
        var playerText = player.ToString();
        return await database.Queryable<GamePenaltyEntity>().AnyAsync(row => row.ApplicationId == application &&
                                                                             row.TargetType == PenaltyTargetTypeEnum.Player && row.TargetId == playerText && row.Status == PenaltyStatusEnum.Active &&
                                                                             (row.ExpireTime == null || row.ExpireTime > now) && (row.AreaId == null || row.AreaId == areaId) &&
                                                                             (row.ActionType == PenaltyActionTypeEnum.Ban || row.ActionType == PenaltyActionTypeEnum.RestrictLogin));
    }

    /// <summary>地址构造器统一校验 HTTP 和 HTTPS，角色操作额外排除内嵌凭据、查询参数和片段。</summary>
    internal static Uri BuildPlayerEndpoint(GameAreaEntity area, string action)
    {
        var endpoint = new Uri(GameServerEndpointUrlBuilder.Build(area, GameServerEndpointKindEnum.ClientDispatch, action));
        if (endpoint.UserInfo.Length != 0 || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0)
        {
            throw new InvalidOperationException("游戏服角色接口地址不能包含凭据、查询参数或片段。");
        }

        return endpoint;
    }

    /// <summary>
    /// 改名：先由游戏服明确接受（HTTP 2xx 且回执经 <see cref="JudgeRenameReceipt"/> 判为 <see cref="RenameReceiptVerdict.Accepted"/>），
    /// 再登记本地名称。非 2xx、回执不满足契约、超时或连接失败都视为游戏服未改名，本地名称保持不变。
    /// </summary>
    private async Task<RenameOutcome> RenameAsync(GameAreaEntity area, GamePlayerEntity player, string name, CancellationToken cancellation)
    {
        var endpoint = BuildPlayerEndpoint(area, ChangeNameAction);

        ClientRequestTrace.Current?.Step("请求游戏服改名");
        using (var client = clients.CreateClient(nameof(GamePlayerSessionService)))
        using (var content = new StringContent(JsonHelper.Serialize(new PlayerChangeNameRequest(player.Id, name), JsonSerializerOptions.Default),
                   System.Text.Encoding.UTF8, "application/json"))
        using (var response = await SendAsync(client, endpoint, content, cancellation))
        {
            if (response == null || !response.IsSuccessStatusCode)
            {
                LogHelper.Warning($"GamePlayer ChangeName 游戏服未接受改名 status={(response == null ? "transport" : ((int)response.StatusCode).ToString())} playerId={player.Id} areaId={player.AreaId}");
                return RenameOutcome.RemoteRejected;
            }

            // 不靠反序列化异常冒泡：零字节、非 JSON、code 缺失或类型不符、data 形态不符、名称不符都显式判为未接受。
            ClientRequestTrace.Current?.Step("读取改名回执");
            var verdict = JudgeRenameReceipt(await response.Content.ReadAsStringAsync(cancellation), name);
            ClientRequestTrace.Current?.Write($"改名回执={verdict}");
            if (verdict != RenameReceiptVerdict.Accepted)
            {
                LogHelper.Warning($"GamePlayer ChangeName 游戏服回执非成功 verdict={verdict} playerId={player.Id} areaId={player.AreaId}");
                return RenameOutcome.RemoteRejected;
            }
        }

        ClientRequestTrace.Current?.Step("保存角色名称");
        return await SaveNameAsync(player, name);
    }

    /// <summary>
    /// 改名回执判据（ClientDispatch 线协议，不改跨仓契约）。接受旧版 2.8.x「data 为回执 JSON 字符串」与「data 为对象」两种形态，
    /// 两种都要满足非空与类型校验：信封为 JSON 对象且 <c>code</c> 显式存在、为整数 0；<c>data</c> 为非空字符串（内容为 JSON 对象）
    /// 或 JSON 对象；对象含非空字符串 <c>Name</c> 且与 <paramref name="expectedName"/> 序数相等。<c>CurrentTimes</c> 不参与判定（Admin 不消费）。
    /// </summary>
    internal static RenameReceiptVerdict JudgeRenameReceipt(string? body, string expectedName)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return RenameReceiptVerdict.EmptyBody;
        }

        using (var envelope = ParseJson(body))
        {
            if (envelope == null)
            {
                return RenameReceiptVerdict.Unparsable;
            }

            if (envelope.RootElement.ValueKind != JsonValueKind.Object)
            {
                return RenameReceiptVerdict.EnvelopeInvalid;
            }

            if (!envelope.RootElement.TryGetProperty(EnvelopeCode, out var code) || code.ValueKind != JsonValueKind.Number ||
                !code.TryGetInt32(out var codeValue))
            {
                return RenameReceiptVerdict.EnvelopeInvalid;
            }

            if (codeValue != EnvelopeSuccessCode)
            {
                return RenameReceiptVerdict.CodeNotSuccess;
            }

            if (!envelope.RootElement.TryGetProperty(EnvelopeData, out var data))
            {
                return RenameReceiptVerdict.DataInvalid;
            }

            if (data.ValueKind == JsonValueKind.Object)
            {
                return JudgeReceiptData(data, expectedName);
            }

            if (data.ValueKind != JsonValueKind.String || data.GetString() is not { Length: > 0 } payload)
            {
                return RenameReceiptVerdict.DataInvalid;
            }

            // 旧版 2.8.x 信封：data 是回执 JSON 字符串，字符串内容必须是 JSON 对象。
            using (var receipt = ParseJson(payload))
            {
                return receipt == null || receipt.RootElement.ValueKind != JsonValueKind.Object
                    ? RenameReceiptVerdict.DataInvalid
                    : JudgeReceiptData(receipt.RootElement, expectedName);
            }
        }
    }

    /// <summary>回执对象须含非空字符串 <c>Name</c>，且与请求名序数相等。</summary>
    private static RenameReceiptVerdict JudgeReceiptData(JsonElement receipt, string expectedName)
    {
        if (!receipt.TryGetProperty(ReceiptName, out var name) || name.ValueKind != JsonValueKind.String ||
            name.GetString() is not { Length: > 0 } receiptName)
        {
            return RenameReceiptVerdict.DataInvalid;
        }

        return string.Equals(receiptName, expectedName, StringComparison.Ordinal)
            ? RenameReceiptVerdict.Accepted
            : RenameReceiptVerdict.NameMismatch;
    }

    /// <summary>解析 JSON 文本；非法 JSON 返回 null，不抛异常。</summary>
    private static JsonDocument? ParseJson(string text)
    {
        try
        {
            return JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>连接失败或超时视为游戏服未明确接受（返回 null）；调用方主动断开仍原样上抛。</summary>
    private static async Task<HttpResponseMessage?> SendAsync(HttpClient client, Uri endpoint, HttpContent content, CancellationToken cancellation)
    {
        try
        {
            return await client.PostAsync(endpoint, content, cancellation);
        }
        catch (Exception failure) when (failure is HttpRequestException ||
                                        (failure is OperationCanceledException && !cancellation.IsCancellationRequested))
        {
            ClientRequestTrace.Current?.Failure(failure);
            return null;
        }
    }

    /// <summary>
    /// 游戏服已明确接受后登记本地名称。条件更新 WHERE Id AND UserId AND AreaId AND IsDeleted=0 AND RowVersion = 调用游戏服之前读到的版本
    /// （<paramref name="player"/> 即该快照；版本 0 或 NULL 的存量行按 RowVersion = 0 OR IS NULL 匹配）。影响 0 行即判定冲突：
    /// 不重读、不盲写、不返回成功，由调用方回 409，日志标记需人工核对。远端此时可能已改名，Admin 不回滚远端。
    /// 多实例下只有这一道防线：另一实例或后台在本次调用期间推进了版本，本次回执一律不落库。
    /// </summary>
    private async Task<RenameOutcome> SaveNameAsync(GamePlayerEntity player, string name)
    {
        var version = player.RowVersion ?? 0;
        var next = version + 1;
        // 本版 SqlSugar 的 Updateable 默认不套全局过滤器，归属、未删除与行版本全部写进条件。
        var update = database.Updateable<GamePlayerEntity>()
            .SetColumns(row => row.Name == name)
            .SetColumns(row => row.UpdateTime == TimerHelper.UnixTimeSeconds())
            .SetColumns(row => row.RowVersion == next)
            .Where(row => row.Id == player.Id && row.UserId == player.UserId && row.AreaId == player.AreaId && row.IsDeleted == false);
        update = version == 0
            ? update.Where(row => row.RowVersion == 0 || row.RowVersion == null)
            : update.Where(row => row.RowVersion == version);
        if (await update.ExecuteCommandAsync() == 1)
        {
            player.Name = name;
            player.RowVersion = next;
            return RenameOutcome.Renamed;
        }

        LogHelper.Warning($"GamePlayer ChangeName 远端可能已改名、本地未更新，需人工核对 playerId={player.Id} areaId={player.AreaId} expectedRowVersion={version}");
        return RenameOutcome.VersionConflict;
    }

    private async Task<GamePlayerEntity?> RegisterAsync(GameLoginIdentityEntity identity, string scope, GameAreaEntity area, CancellationToken cancellation)
    {
        var endpoint = BuildPlayerEndpoint(area, RegistrationAction);

        var requestId = Guid.NewGuid().ToString("N");
        ClientRequestTrace.Current?.Step("签发注册票据");
        var ticket = await SignAsync(identity, scope, area.Id, null, requestId);
        ClientRequestTrace.Current?.Step("请求游戏服注册角色");
        using (var client = clients.CreateClient(nameof(GamePlayerSessionService)))
        using (var content = new StringContent(JsonHelper.Serialize(new { Ticket = ticket }, JsonSerializerOptions.Default), System.Text.Encoding.UTF8, "application/json"))
        using (var response = await client.PostAsync(endpoint, content, cancellation))
        {
            response.EnsureSuccessStatusCode();
            ClientRequestTrace.Current?.Step("读取注册回执");
            var json = await response.Content.ReadAsStringAsync(cancellation);
            var result = JsonHelper.Deserialize<RegistrationResponse>(json, JsonSerializerOptions.Default);
            if (result == null || result.AccountId != identity.UserId.ToString() || result.AreaId != area.Id.ToString() ||
                result.RequestId != requestId || !long.TryParse(result.PlayerId, out var player) || player <= 0 ||
                player.ToString() != result.PlayerId || player == identity.UserId)
            {
                return null;
            }

            var registration = new GamePlayerEntity
            {
                Id = player, AreaId = area.Id, UserId = identity.UserId, Name = "Player-" + player, Description = string.Empty,
                IsEnabled = true, IsDeleted = false, Level = 1, State = 0, IsSandbox = false
            };
            try
            {
                ClientRequestTrace.Current?.Step("保存注册角色");
                await database.Insertable(registration).ExecuteCommandAsync();
            }
            catch (Exception failure) when (GamePlayerOrderStorage.IsUniqueViolation(failure))
            {
                // 并发或提交后丢包时，必须从主库重新核对同一个角色的归属。
            }

            ClientRequestTrace.Current?.Step("重读注册角色");
            return await database.Queryable<GamePlayerEntity>().SingleAsync(row => row.Id == player &&
                                                                                   row.UserId == identity.UserId && row.AreaId == area.Id && row.IsEnabled == true && row.IsDeleted == false);
        }
    }

    private async Task<string> SignAsync(GameLoginIdentityEntity identity, string scope, long area, long? player, string requestId)
    {
        var claims = new ClaimsIdentity(new[]
        {
            new Claim(ClientApiTokenIssuer.TokenUseClaim, player.HasValue ? LoginUse : RegistrationAction),
            new Claim(ClientApiTokenIssuer.UserIdClaim, identity.UserId.ToString()),
            new Claim(AreaClaim, area.ToString()), new Claim(ScopeClaim, scope),
            new Claim(JwtRegisteredClaimNames.Sub, identity.SubjectDigest), new Claim(JwtRegisteredClaimNames.Jti, requestId)
        });
        if (player.HasValue)
        {
            claims.AddClaim(new Claim(PlayerClaim, player.Value.ToString()));
        }

        var now = DateTime.UtcNow;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = ClientApiPlatformDefaults.GameLoginTicketIssuer, Audience = ClientApiPlatformDefaults.GameLoginTicketAudience,
            SigningCredentials = (await keys.ResolveSigningKeyAsync()).SigningCredentials, Subject = claims,
            NotBefore = now, IssuedAt = now, Expires = now.AddMinutes(2)
        });
    }
}
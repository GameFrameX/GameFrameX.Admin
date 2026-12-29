using System.Security.Claims;
using System.Text.Json;
using GameFrameX.Application.ServerCenter;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Client.Api.Services.ClientApiOptions;
using GameFrameX.Client.Api.Services.GameLoginTicket;
using GameFrameX.Core.Middleware;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Enum;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SqlSugar;

namespace GameFrameX.Client.Api.Services.Auth;

/// <summary>仅使用账号凭证中的归属。游戏服先持久化角色，Admin 再登记其返回的编号。</summary>
public sealed class GamePlayerService
{
    private const string AreaSetting = "AreaId";
    private const string RegistrationAction = "game_player_register";
    private const string LoginUse = "game_player_login";
    private const string ScopeClaim = "loginScope";
    private const string AreaClaim = "areaId";
    private const string PlayerClaim = "playerId";
    private readonly GameSessionLogin accounts;
    private readonly ISqlSugarClient database;
    private readonly IConfiguration configuration;
    private readonly IHttpClientFactory clients;
    private readonly IGameLoginTicketKeyResolver keys;

    public GamePlayerService(GameSessionLogin accounts, ISqlSugarClient database, IConfiguration configuration,
        IHttpClientFactory clients, IGameLoginTicketKeyResolver keys)
    {
        this.accounts = accounts;
        this.database = database;
        this.configuration = configuration;
        this.clients = clients;
        this.keys = keys;
    }

    public sealed record PlayerRequest(long PackageId, string Channel, long? PlayerId);

    /// <summary>角色列表成功响应的 data。</summary>
    public sealed record PlayerListResponse(string AccountId, string AreaId, string[] PlayerIds);

    /// <summary>角色注册成功响应的 data。</summary>
    public sealed record PlayerRegistrationResponse(string AccountId, string AreaId, string PlayerId);

    /// <summary>角色登录成功响应的 data，Token 只交给游戏服握手。</summary>
    public sealed record PlayerLoginResponse(string AccountId, string AreaId, string PlayerId, string Token);
    private sealed record RegistrationResponse(string AccountId, string PlayerId, string AreaId, string RequestId);
    private enum Operation { List, Register, Login }

    internal static void Map(WebApplication application)
    {
        foreach (var operation in Enum.GetValues<Operation>())
        {
            application.MapPost("/api/GamePlayer/" + operation, (HttpContext context, GamePlayerService service, PlayerRequest request) =>
                service.accounts.AuthorizePlayerAsync(context, request.PackageId, request.Channel,
                    (identity, scope) => service.ExecuteAsync(identity, scope, operation, request.PlayerId, context)))
                .WithMetadata(new GameSessionLogin.LoginEndpoint());
        }
    }

    private async Task<IResult> ExecuteAsync(GameLoginIdentityEntity identity, string scope, Operation operation, long? requested, HttpContext context)
    {
        if (operation == Operation.Login ? requested is not > 0 : requested.HasValue) { return ClientApiEnvelope.BadRequest(); }
        var account = identity.UserId;
        var application = identity.ApplicationId;
        var areaId = configuration.GetValue<long>($"{GameSessionLogin.ConfigurationSection}:{identity.PackageId}:{AreaSetting}");
        if (areaId <= 0) { return ClientApiEnvelope.Unavailable(); }
        await new ApplicationRuntimeResolver(database).RequireAsync(context, identity.PackageId, areaId);
        var area = await database.Queryable<GameAreaEntity>().SingleAsync(row => row.Id == areaId && row.ApplicationId == application);
        if (area == null || area.ServerStatus != GameServerStatus.Online) { return ClientApiEnvelope.Unavailable(); }

        // 单分包固定区服。停用、删除或仅有其他区角色时禁止把不可用误判为首次注册。
        var roles = await database.Queryable<GameRoleEntity>().ClearFilter()
            .Where(row => row.UserId == account && SqlFunc.Subqueryable<GameAreaEntity>()
                .Where(server => server.Id == row.AreaId && server.ApplicationId == application).Any())
            .OrderBy(row => row.Id).ToListAsync();
        var available = roles.Where(row => row.AreaId == areaId && row.IsEnabled == true && row.IsDeleted == false && row.Id > 0).ToArray();
        if (roles.Count != 0 && available.Length == 0) { return ClientApiEnvelope.Rejected(StatusCodes.Status409Conflict, GameRoleErrorCode.RoleBanned); }
        if (operation == Operation.List)
        {
            return ClientApiEnvelope.Success(new PlayerListResponse(account.ToString(), areaId.ToString(),
                available.Select(role => role.Id.ToString()).ToArray()));
        }
        if (operation == Operation.Register)
        {
            var player = available.FirstOrDefault() ?? await RegisterAsync(identity, scope, area, context.RequestAborted);
            if (player == null) { return ClientApiEnvelope.Rejected(StatusCodes.Status409Conflict, CommonErrorCode.ConcurrencyConflict); }
            return ClientApiEnvelope.Success(new PlayerRegistrationResponse(account.ToString(), areaId.ToString(), player.Id.ToString()));
        }
        var selected = available.SingleOrDefault(row => row.Id == requested);
        if (selected == null) { return ClientApiEnvelope.Forbidden(); }
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var playerText = selected.Id.ToString();
        if (await database.Queryable<GamePenaltyEntity>().AnyAsync(row => row.ApplicationId == application &&
            row.TargetType == PenaltyTargetTypeEnum.Role && row.TargetId == playerText && row.Status == PenaltyStatusEnum.Active &&
            (row.ExpireTime == null || row.ExpireTime > now) && (row.AreaId == null || row.AreaId == areaId) &&
            (row.ActionType == PenaltyActionTypeEnum.Ban || row.ActionType == PenaltyActionTypeEnum.RestrictLogin)))
        {
            return ClientApiEnvelope.Rejected(StatusCodes.Status403Forbidden, GameRoleErrorCode.RoleBanned);
        }
        var token = await SignAsync(identity, scope, areaId, selected.Id, Guid.NewGuid().ToString("N"));
        return ClientApiEnvelope.Success(new PlayerLoginResponse(account.ToString(), areaId.ToString(), playerText, token));
    }

    private async Task<GameRoleEntity?> RegisterAsync(GameLoginIdentityEntity identity, string scope, GameAreaEntity area, CancellationToken cancellation)
    {
        var endpoint = new Uri(GameServerEndpointUrlBuilder.Build(area, GameServerEndpointKindEnum.ClientDispatch, RegistrationAction));
        if ((endpoint.Scheme != Uri.UriSchemeHttps && !endpoint.IsLoopback) || endpoint.UserInfo.Length != 0 ||
            endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0) { throw new InvalidOperationException(); }
        var requestId = Guid.NewGuid().ToString("N");
        var ticket = await SignAsync(identity, scope, area.Id, null, requestId);
        using (var client = clients.CreateClient(nameof(GamePlayerService)))
        using (var content = new StringContent(JsonHelper.Serialize(new { Ticket = ticket }, JsonSerializerOptions.Default), System.Text.Encoding.UTF8, "application/json"))
        using (var response = await client.PostAsync(endpoint, content, cancellation))
        {
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync(cancellation);
            var result = JsonHelper.Deserialize<RegistrationResponse>(json, JsonSerializerOptions.Default);
            if (result == null || result.AccountId != identity.UserId.ToString() || result.AreaId != area.Id.ToString() ||
                result.RequestId != requestId || !long.TryParse(result.PlayerId, out var player) || player <= 0 ||
                player.ToString() != result.PlayerId || player == identity.UserId) { return null; }
            var role = new GameRoleEntity
            {
                Id = player, AreaId = area.Id, UserId = identity.UserId, Name = "Player-" + player, Description = string.Empty,
                IsEnabled = true, IsDeleted = false, Level = 1, State = 0, IsSandbox = false
            };
            try
            {
                await database.Insertable(role).ExecuteCommandAsync();
            }
            catch (Exception failure) when (PurchaseOrderService.IsUniqueViolation(failure))
            {
                // 并发或提交后丢包时，必须从主库重新核对同一个角色的归属。
            }
            return await database.Queryable<GameRoleEntity>().SingleAsync(row => row.Id == player &&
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
        if (player.HasValue) { claims.AddClaim(new Claim(PlayerClaim, player.Value.ToString())); }
        var now = DateTime.UtcNow;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = ClientApiPlatformDefaults.GameLoginTicketIssuer, Audience = ClientApiPlatformDefaults.GameLoginTicketAudience,
            SigningCredentials = (await keys.ResolveSigningKeyAsync()).SigningCredentials, Subject = claims,
            NotBefore = now, IssuedAt = now, Expires = now.AddMinutes(2)
        });
    }
}

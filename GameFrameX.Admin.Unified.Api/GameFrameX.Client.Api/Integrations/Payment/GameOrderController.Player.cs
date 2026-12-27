using System.Text.Json.Serialization;
using GameFrameX.Client.Api.GameOrder.Dto;
using GameFrameX.Client.Api.GameOrder.Services;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Core.Middleware;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.WechatMiniGame;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace GameFrameX.Client.Api.Integrations.Payment;

public partial class GameOrderController
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed class PlayerOrderRequest
    {
        public long PackageId { get; init; }
        public string Channel { get; init; } = string.Empty;
        public string PlayerId { get; init; } = string.Empty;
        public string AreaId { get; init; } = string.Empty;
        public string? ExpectedEnvironment { get; init; }
        public string? OrderId { get; init; }
        public string? Cursor { get; init; }
        public CreateOrderRequest? Order { get; init; }
    }

    // 独立玩家路由只接受游戏登录会话。保留机器建单、查询和回调的原鉴权。
    internal static void MapPlayerOrders(WebApplication application)
    {
        foreach (var operation in new[] { nameof(Create), nameof(QueryOrder), nameof(ListPendingOrders) })
        {
            application.MapPost("/api/GamePlayerOrder/" + operation,
                (HttpContext context, GameSessionLogin accounts, PlayerOrderRequest request) =>
                    accounts.AuthorizePlayerAsync(context, request.PackageId, request.Channel,
                        (identity, scope) => ExecutePlayerOrderAsync(context, identity, scope, request, operation)))
                .WithMetadata(new GameSessionLogin.LoginEndpoint());
        }
    }

    private static async Task<IResult> ExecutePlayerOrderAsync(HttpContext context, GameLoginIdentityEntity identity,
        string loginScope, PlayerOrderRequest request, string operation)
    {
        var services = context.RequestServices;
        var database = services.GetRequiredService<ISqlSugarClient>();
        var application = identity.ApplicationId;
        var package = identity.PackageId;
        var options = services.GetRequiredService<IWeChatMiniGameOptionsProvider>();
        var settings = options.FindForPackage(application, package);
        if (settings == null || string.IsNullOrWhiteSpace(identity.PayerDigest) ||
            loginScope != $"{application}:{package}:{WeChatMiniGameLoginProvider.ProviderName}:{settings.AppId}")
        {
            return Results.StatusCode(403);
        }

        try
        {
            var area = PurchaseOrderPlayerScope.ReadCanonicalId(request.AreaId);
            var player = PurchaseOrderPlayerScope.ReadCanonicalId(request.PlayerId);
            if (area != services.GetRequiredService<IConfiguration>().GetValue<long>($"GameSessionLogin:{package}:AreaId") ||
                await new ApplicationRuntimeResolver(database).RequireAsync(context, package, area) != application)
            {
                return Results.StatusCode(403);
            }
            var role = await database.Queryable<GameRoleEntity>().FirstAsync(row => row.Id == player &&
                row.UserId == identity.UserId && row.AreaId == area && row.IsEnabled == true && row.IsDeleted == false);
            if (role == null) { return Results.StatusCode(403); }
            var caller = new PurchaseOrderCaller
            {
                ApplicationId = application, SourcePackageId = package, UserId = identity.UserId,
                PlayerId = player, AreaId = area, RoleRegisterTime = role.CreatedTime, WeChatPayerDigest = identity.PayerDigest,
                ExpectedEnvironment = request.ExpectedEnvironment
            };
            var scope = caller.WithEnvironment(role.IsSandbox == true ? PurchaseOrderEnvironment.Sandbox : PurchaseOrderEnvironment.Release);
            var contract = services.GetRequiredService<IOptions<PurchaseOrderContractOptions>>().Value;
            var clock = services.GetRequiredService<TimeProvider>();
            var service = new PurchaseOrderService(database, contract, clock);
            if (operation == nameof(Create))
            {
                if (request.Order == null || request.Cursor != null || request.OrderId != null) { return Results.BadRequest(); }
                var intent = PurchaseOrderIntentParser.Parse(request.Order);
                if (request.ExpectedEnvironment != scope.Environment || intent.ApplicationId != application || request.Order.PackageId != package || intent.AccountId != identity.UserId ||
                    intent.PlayerId != player || intent.AreaId != area || intent.Channel != WeChatMiniGameLoginProvider.ProviderName)
                {
                    return Results.StatusCode(403);
                }
                var now = clock.GetUtcNow().ToUnixTimeSeconds();
                if (await database.Queryable<GamePenaltyEntity>().AnyAsync(row => row.ApplicationId == application &&
                    row.TargetType == PenaltyTargetTypeEnum.Role && row.TargetId == request.PlayerId &&
                    row.Status == PenaltyStatusEnum.Active && (row.ExpireTime == null || row.ExpireTime > now) &&
                    (row.AreaId == null || row.AreaId == area) &&
                    (row.ActionType == PenaltyActionTypeEnum.Ban || row.ActionType == PenaltyActionTypeEnum.RestrictLogin)))
                {
                    return Results.StatusCode(403);
                }
                var payment = options.FindPayment(application, package, scope.Environment);
                if (payment == null || !payment.IsUsable() || payment.AppId != settings.AppId || payment.RequirePurchaseEnvelope)
                {
                    return Results.StatusCode(503);
                }
                var session = await services.GetRequiredService<IWeChatMiniGameSessionStore>()
                    .FindLatestAsync(application, package, settings.AppId, identity.UserId, context.RequestAborted);
                if (session == null || string.IsNullOrEmpty(session.OpenId) || string.IsNullOrEmpty(session.SessionKey) ||
                    WeChatMiniGameSignature.PayerDigest(settings.AppId, session.OpenId) != identity.PayerDigest)
                {
                    return Results.StatusCode(403);
                }
                var result = await CreateVerifiedAsync(database, service, caller, intent, clock, options,
                    services.GetServices<IPurchasePaymentPayloadProvider>(), services.GetRequiredService<IHttpClientFactory>(), request.Order.Price);
                return Results.Json(new { code = result.Code, message = result.Message, data = result.Data }, GameSessionLogin.Wire);
            }
            if (request.Order != null || request.ExpectedEnvironment != null) { return Results.BadRequest(); }
            if (operation == nameof(QueryOrder))
            {
                if (request.Cursor != null || string.IsNullOrWhiteSpace(request.OrderId)) { return Results.BadRequest(); }
                var order = await service.FindVisibleAsync(scope, request.OrderId);
                if (order == null) { return Results.NotFound(); }
                return Results.Json(new { code = 0, data = ToSnapshot<PurchaseOrderSnapshotResponse>(order) }, GameSessionLogin.Wire);
            }
            if (request.OrderId != null || request.Cursor?.Length > 4096) { return Results.BadRequest(); }
            var page = await service.ListPendingAsync(scope, request.Cursor, Math.Clamp(contract.DefaultPageLimit, 1, contract.MaxPageLimit));
            return Results.Json(new { code = 0, data = new PurchaseOrderPageResponse
            {
                AsOf = page.AsOf, NextCursor = page.NextCursor,
                Items = page.Orders.Select(ToSnapshot<PurchaseOrderSnapshotResponse>).ToList()
            } }, GameSessionLogin.Wire);
        }
        catch (PurchaseOrderException) { return Results.BadRequest(); }
    }
}

using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Core.Middleware;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.WechatMiniGame;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePlayerOrder;

public partial class GamePlayerOrderController
{
    internal static async Task<IResult> ExecutePlayerOrderAsync(HttpContext context, GameLoginIdentityEntity identity,
        string loginScope, GamePlayerOrderSessionRequest request, string operation)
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
            return ClientApiEnvelope.Forbidden();
        }

        try
        {
            var area = GamePlayerOrderScopeResolver.ReadCanonicalId(request.AreaId);
            var playerId = GamePlayerOrderScopeResolver.ReadCanonicalId(request.PlayerId);
            if (area != await GameFrameX.Core.Service.Application.ApplicationResourceQuery.LoginAreaAsync(database, application, package) ||
                await new ApplicationRuntimeResolver(database).RequireAsync(context, package, area) != application)
            {
                return ClientApiEnvelope.Forbidden();
            }

            var player = await database.Queryable<GamePlayerEntity>().FirstAsync(row => row.Id == playerId &&
                                                                                        row.UserId == identity.UserId && row.AreaId == area && row.IsEnabled == true && row.IsDeleted == false);
            if (player == null)
            {
                return ClientApiEnvelope.Forbidden();
            }

            var caller = new GamePlayerOrderCaller
            {
                ApplicationId = application, SourcePackageId = package, UserId = identity.UserId,
                PlayerId = playerId, AreaId = area, PlayerRegisterTime = player.CreatedTime, WeChatPayerDigest = identity.PayerDigest,
                ExpectedEnvironment = request.ExpectedEnvironment
            };
            var scope = caller.WithEnvironment(player.IsSandbox == true ? GamePlayerOrderEnvironment.Sandbox : GamePlayerOrderEnvironment.Release);
            var contract = services.GetRequiredService<IOptions<GamePlayerOrderOptions>>().Value;
            var clock = services.GetRequiredService<TimeProvider>();
            var query = new GamePlayerOrderQueryService(database, services.GetRequiredService<IOptions<GamePlayerOrderOptions>>(), clock);
            if (operation == nameof(Create))
            {
                if (request.Order == null || request.Cursor != null || request.OrderId != null)
                {
                    return ClientApiEnvelope.BadRequest();
                }

                var intent = GamePlayerOrderIntentParser.Parse(request.Order);
                if (request.ExpectedEnvironment != scope.Environment || intent.ApplicationId != application || request.Order.PackageId != package || intent.AccountId != identity.UserId ||
                    intent.PlayerId != playerId || intent.AreaId != area || intent.Channel != WeChatMiniGameLoginProvider.ProviderName)
                {
                    return ClientApiEnvelope.Forbidden();
                }

                var now = clock.GetUtcNow().ToUnixTimeSeconds();
                if (await database.Queryable<GamePenaltyEntity>().AnyAsync(row => row.ApplicationId == application &&
                                                                                  row.TargetType == PenaltyTargetTypeEnum.Player && row.TargetId == request.PlayerId &&
                                                                                  row.Status == PenaltyStatusEnum.Active && (row.ExpireTime == null || row.ExpireTime > now) &&
                                                                                  (row.AreaId == null || row.AreaId == area) &&
                                                                                  (row.ActionType == PenaltyActionTypeEnum.Ban || row.ActionType == PenaltyActionTypeEnum.RestrictLogin)))
                {
                    return ClientApiEnvelope.Rejected(StatusCodes.Status403Forbidden, GamePlayerErrorCode.PlayerBanned);
                }

                var payment = options.FindPayment(application, package, scope.Environment);
                if (payment == null || !payment.IsUsable() || payment.AppId != settings.AppId || payment.RequirePurchaseEnvelope)
                {
                    return ClientApiEnvelope.Unavailable();
                }

                var session = await services.GetRequiredService<IWeChatMiniGameSessionStore>()
                    .FindLatestAsync(application, package, settings.AppId, identity.UserId, context.RequestAborted);
                if (session == null || string.IsNullOrEmpty(session.OpenId) || string.IsNullOrEmpty(session.SessionKey) ||
                    WeChatMiniGameSignature.PayerDigest(settings.AppId, session.OpenId) != identity.PayerDigest)
                {
                    return ClientApiEnvelope.Forbidden();
                }

                var result = await CreateVerifiedAsync(new GamePlayerOrderCreationService(database, clock), caller, intent, clock, options,
                    services.GetServices<IPurchasePaymentPayloadProvider>(), services.GetRequiredService<IHttpClientFactory>(), request.Order.Price);
                return ClientApiEnvelope.Json(result);
            }

            if (request.Order != null || request.ExpectedEnvironment != null)
            {
                return ClientApiEnvelope.BadRequest();
            }

            if (operation == nameof(QueryOrder))
            {
                if (request.Cursor != null || string.IsNullOrWhiteSpace(request.OrderId))
                {
                    return ClientApiEnvelope.BadRequest();
                }

                var order = await query.FindVisibleAsync(scope, request.OrderId);
                if (order == null)
                {
                    return ClientApiEnvelope.NotFound();
                }

                return ClientApiEnvelope.Success(ToSnapshot<GamePlayerOrderQueryResponse>(order));
            }

            if (request.OrderId != null || request.Cursor?.Length > 4096)
            {
                return ClientApiEnvelope.BadRequest();
            }

            var page = await query.ListPendingAsync(scope, request.Cursor, Math.Clamp(contract.DefaultPageLimit, 1, contract.MaxPageLimit));
            return ClientApiEnvelope.Success(ToPageResponse(page));
        }
        catch (GamePlayerOrderException)
        {
            return ClientApiEnvelope.BadRequest();
        }
    }
}
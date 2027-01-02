using GameFrameX.Core.Logging;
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
        ClientRequestTrace.Current?.Step("查询微信分包配置");
        var settings = options.FindForPackage(application, package);
        ClientRequestTrace.Current?.Step("核对登录作用域", $"微信配置存在={settings != null} 已绑定付款人={!string.IsNullOrWhiteSpace(identity.PayerDigest)}");
        if (settings == null || string.IsNullOrWhiteSpace(identity.PayerDigest) ||
            loginScope != $"{application}:{package}:{WeChatMiniGameLoginProvider.ProviderName}:{settings.AppId}")
        {
            return ClientApiEnvelope.Forbidden();
        }

        try
        {
            ClientRequestTrace.Current?.Step("解析区服与角色编号");
            var area = GamePlayerOrderScopeResolver.ReadCanonicalId(request.AreaId);
            var playerId = GamePlayerOrderScopeResolver.ReadCanonicalId(request.PlayerId);
            ClientRequestTrace.Current?.Step("查询登录区服", $"ApplicationId={application} PackageId={package} AreaId={area} PlayerId={playerId}");
            if (area != await GameFrameX.Core.Service.Application.ApplicationResourceQuery.LoginAreaAsync(database, application, package))
            {
                return ClientApiEnvelope.Forbidden();
            }

            ClientRequestTrace.Current?.Step("校验区服应用归属");
            if (await new ApplicationRuntimeResolver(database).RequireAsync(context, package, area) != application)
            {
                return ClientApiEnvelope.Forbidden();
            }

            ClientRequestTrace.Current?.Step("校验角色归属与启用状态");
            var player = await database.Queryable<GamePlayerEntity>().FirstAsync(row => row.Id == playerId &&
                                                                                        row.UserId == identity.UserId && row.AreaId == area && row.IsEnabled == true && row.IsDeleted == false);
            if (player == null)
            {
                return ClientApiEnvelope.Forbidden();
            }

            var caller = new GamePlayerOrderCaller
            {
                ApplicationId = application, SourcePackageId = package, UserId = identity.UserId,
                PlayerId = playerId, AreaId = area, PlayerRegisterTime = player.CreatedTime, WeChatPayerDigest = identity.PayerDigest
            };
            var scope = caller.WithEnvironment(player.IsSandbox == true ? GamePlayerOrderEnvironment.Sandbox : GamePlayerOrderEnvironment.Release);
            var contract = services.GetRequiredService<IOptions<GamePlayerOrderOptions>>().Value;
            var clock = services.GetRequiredService<TimeProvider>();
            var query = new GamePlayerOrderQueryService(database, services.GetRequiredService<IOptions<GamePlayerOrderOptions>>(), clock);
            if (operation == nameof(Create))
            {
                ClientRequestTrace.Current?.Step("校验建单参数");
                if (request.Order == null || request.Cursor != null || request.OrderId != null)
                {
                    return ClientApiEnvelope.BadRequest();
                }

                ClientRequestTrace.Current?.Step("解析购买意图");
                var intent = GamePlayerOrderIntentParser.Parse(request.Order);
                ClientRequestTrace.Current?.Step("校验订单身份与渠道");
                if (intent.ApplicationId != application || request.Order.PackageId != package || intent.AccountId != identity.UserId ||
                    intent.PlayerId != playerId || intent.AreaId != area || intent.Channel != WeChatMiniGameLoginProvider.ProviderName)
                {
                    ClientRequestTrace.Current?.Write($"匹配情况 应用={intent.ApplicationId == application} 分包={request.Order.PackageId == package} 账号={intent.AccountId == identity.UserId} 角色={intent.PlayerId == playerId} 区服={intent.AreaId == area} 渠道={intent.Channel == WeChatMiniGameLoginProvider.ProviderName}");
                    return ClientApiEnvelope.Forbidden();
                }

                ClientRequestTrace.Current?.Step("检查角色处罚");
                var now = clock.GetUtcNow().ToUnixTimeSeconds();
                if (await database.Queryable<GamePenaltyEntity>().AnyAsync(row => row.ApplicationId == application &&
                                                                                  row.TargetType == PenaltyTargetTypeEnum.Player && row.TargetId == request.PlayerId &&
                                                                                  row.Status == PenaltyStatusEnum.Active && (row.ExpireTime == null || row.ExpireTime > now) &&
                                                                                  (row.AreaId == null || row.AreaId == area) &&
                                                                                  (row.ActionType == PenaltyActionTypeEnum.Ban || row.ActionType == PenaltyActionTypeEnum.RestrictLogin)))
                {
                    return ClientApiEnvelope.Rejected(StatusCodes.Status403Forbidden, GamePlayerErrorCode.PlayerBanned);
                }

                ClientRequestTrace.Current?.Step("查询支付配置", $"环境={scope.Environment}");
                var payment = options.FindPayment(application, package, scope.Environment);
                var usable = payment?.IsUsable() == true;
                ClientRequestTrace.Current?.Step("校验支付配置", $"配置存在={payment != null} 可用={usable} 应用匹配={payment?.AppId == settings.AppId} 需要购买信封={payment?.RequirePurchaseEnvelope}");
                if (payment == null || !usable || payment.AppId != settings.AppId || payment.RequirePurchaseEnvelope)
                {
                    return ClientApiEnvelope.Unavailable();
                }

                ClientRequestTrace.Current?.Step("读取微信支付会话");
                var session = await services.GetRequiredService<IWeChatMiniGameSessionStore>()
                    .FindLatestAsync(application, package, settings.AppId, identity.UserId, context.RequestAborted);
                ClientRequestTrace.Current?.Step("校验支付会话与付款人", $"会话存在={session != null} 付款标识存在={!string.IsNullOrEmpty(session?.OpenId)} 会话凭据存在={!string.IsNullOrEmpty(session?.SessionKey)}");
                if (session == null || string.IsNullOrEmpty(session.OpenId) || string.IsNullOrEmpty(session.SessionKey) ||
                    WeChatMiniGameSignature.PayerDigest(settings.AppId, session.OpenId) != identity.PayerDigest)
                {
                    return ClientApiEnvelope.Forbidden();
                }

                caller = caller with { PlayerEnvironmentSnapshot = scope.Environment };
                ClientRequestTrace.Current?.Step("进入建单核心");
                var result = await CreateVerifiedAsync(new GamePlayerOrderCreationService(database, clock), caller, intent, clock, options,
                    services.GetServices<IPurchasePaymentPayloadProvider>(), services.GetRequiredService<IHttpClientFactory>(), request.Order.Price);
                return ClientApiEnvelope.Json(result);
            }

            if (request.Order != null)
            {
                return ClientApiEnvelope.BadRequest();
            }

            if (operation == nameof(QueryOrder))
            {
                if (request.Cursor != null || string.IsNullOrWhiteSpace(request.OrderId))
                {
                    return ClientApiEnvelope.BadRequest();
                }

                ClientRequestTrace.Current?.Step("查询玩家可见订单");
                var order = await query.FindVisibleAsync(scope, request.OrderId);
                ClientRequestTrace.Current?.Write($"查到可见订单={order != null} OrderId={order?.OrderId} 状态={order?.Status}");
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

            ClientRequestTrace.Current?.Step("查询待处理订单分页");
            var page = await query.ListPendingAsync(scope, request.Cursor, Math.Clamp(contract.DefaultPageLimit, 1, contract.MaxPageLimit));
            ClientRequestTrace.Current?.Write($"订单数={page.Orders.Count} 还有下一页={page.NextCursor != null}");
            return ClientApiEnvelope.Success(ToPageResponse(page));
        }
        catch (GamePlayerOrderException exception)
        {
            ClientRequestTrace.Current?.Write($"会话订单拒绝 业务错误={exception.Code} 支付错误={exception.PaymentCode}");
            return ClientApiEnvelope.BadRequest();
        }
    }
}
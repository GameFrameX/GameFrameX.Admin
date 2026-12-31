using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Payment.WechatMiniGame;
using GameFrameX.Foundation.Json;
using System.Text.Json;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Payment.Abstract;
using GameFrameX.Core.Localization.Errors;
using GameFrameX.Core.Service;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Http.Normalization;
using Microsoft.AspNetCore.Mvc;
using SqlSugar;
using GameFrameX.Client.Api.Integrations.Payment;

namespace GameFrameX.Client.Api.GamePlayerOrder;

public partial class GamePlayerOrderController
{
    /// <summary>
    /// 精确查单：只读，不补建订单、不回放支付载荷；不存在与不可见对外等价。
    /// </summary>
    /// <remarks>
    /// Exact order query: read-only, never creates missing orders and never replays payment payloads; absent and invisible are externally equivalent.
    /// </remarks>
    /// <param name="request">查单请求 / Query request</param>
    /// <returns>订单快照或统一的不存在反馈 / Order snapshot or the uniform not-found response</returns>
    [HttpPost]
    [ProducesResponseType(typeof(HttpJsonResultData<GamePlayerOrderQueryResponse>), 200)]
    public async Task<HttpJsonResultData<GamePlayerOrderQueryResponse>> QueryOrder([FromBody] GamePlayerOrderQueryRequest request)
    {
        var database = PRepository.AsSugarClient();
        var service = new GamePlayerOrderQueryService(database, Microsoft.Extensions.Options.Options.Create(_contractOptions), _clock);
        GamePlayerOrderCaller? caller;
        try
        {
            caller = await GamePlayerOrderScopeResolver.RequireAsync(this, database,
                GamePlayerOrderScopeResolver.ReadCanonicalId(request.PlayerId), GamePlayerOrderScopeResolver.ReadCanonicalId(request.AreaId), request.PackageId);
        }
        catch (GamePlayerOrderException)
        {
            // 令牌、角色或区服不可判定与查无订单对外完全一致，避免泄露他人订单是否存在。
            return HttpJsonResultData<GamePlayerOrderQueryResponse>.Error((int)GamePlayerOrderErrorCode.OrderNotFound, ErrorLocalizer.Localize(GamePlayerOrderErrorCode.OrderNotFound));
        }

        if (caller == null)
        {
            return HttpJsonResultData<GamePlayerOrderQueryResponse>.Error((int)PaymentErrorCode.PackageIdentityRequired, ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired));
        }


        var order = await service.FindVisibleAsync(caller.WithEnvironment(string.Empty), request.OrderId);
        if (order == null)
        {
            return HttpJsonResultData<GamePlayerOrderQueryResponse>.Error((int)GamePlayerOrderErrorCode.OrderNotFound, ErrorLocalizer.Localize(GamePlayerOrderErrorCode.OrderNotFound));
        }

        return HttpJsonResultData<GamePlayerOrderQueryResponse>.Success(ToSnapshot<GamePlayerOrderQueryResponse>(order));
    }

    /// <summary>
    /// 分页恢复本人在途订单：首页建立服务端快照，后续页按不透明游标切片；游标过期、被篡改或跨作用域返回 InvalidCursor。
    /// </summary>
    /// <remarks>
    /// Pages the caller's in-flight orders for recovery: the first page builds a server snapshot and later pages slice it by an opaque cursor;
    /// an expired, tampered or cross-scope cursor returns InvalidCursor.
    /// </remarks>
    /// <param name="request">分页请求 / Paging request</param>
    /// <returns>一页在途订单 / One page of in-flight orders</returns>
    [HttpPost]
    [ProducesResponseType(typeof(HttpJsonResultData<GamePlayerOrderListPendingResponse>), 200)]
    public async Task<HttpJsonResultData<GamePlayerOrderListPendingResponse>> ListPendingOrders([FromBody] GamePlayerOrderListPendingRequest request)
    {
        var database = PRepository.AsSugarClient();
        var service = new GamePlayerOrderQueryService(database, Microsoft.Extensions.Options.Options.Create(_contractOptions), _clock);
        GamePlayerOrderCaller? caller;
        var limit = request.Limit ?? _contractOptions.DefaultPageLimit;
        try
        {
            if (limit <= 0 || limit > _contractOptions.MaxPageLimit)
            {
                throw new GamePlayerOrderException(GamePlayerOrderErrorCode.InvalidRequest);
            }

            caller = await GamePlayerOrderScopeResolver.RequireAsync(this, database,
                GamePlayerOrderScopeResolver.ReadCanonicalId(request.PlayerId), GamePlayerOrderScopeResolver.ReadCanonicalId(request.AreaId), request.PackageId);
        }
        catch (GamePlayerOrderException exception)
        {
            return HttpJsonResultData<GamePlayerOrderListPendingResponse>.Error((int)exception.Code, ErrorLocalizer.Localize(exception.Code));
        }

        if (caller == null)
        {
            return HttpJsonResultData<GamePlayerOrderListPendingResponse>.Error((int)PaymentErrorCode.PackageIdentityRequired, ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired));
        }


        try
        {
            var page = await service.ListPendingAsync(caller.WithEnvironment(string.Empty), request.Cursor, limit);
            return HttpJsonResultData<GamePlayerOrderListPendingResponse>.Success(ToPageResponse(page));
        }
        catch (GamePlayerOrderException exception)
        {
            return HttpJsonResultData<GamePlayerOrderListPendingResponse>.Error((int)exception.Code, ErrorLocalizer.Localize(exception.Code));
        }
    }

    private static GamePlayerOrderListPendingResponse ToPageResponse(GamePlayerOrderPage page)
    {
        return new GamePlayerOrderListPendingResponse
        {
            AsOf = page.AsOf,
            Items = page.Orders.Select(ToSnapshot<GamePlayerOrderQueryResponse>).ToList(),
            NextCursor = page.NextCursor,
        };
    }

    private static T ToSnapshot<T>(GamePlayerOrderEntity order) where T : GamePlayerOrderQueryResponse, new()
    {
        return new T
        {
            OrderId = order.OrderId,
            PlayerId = order.PlayerId,
            AreaId = order.AreaId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ProductId = order.ProductId,
            OfferKey = order.OfferKey,
            Channel = order.PayChannel,
            Env = order.Environment,
            AmountMinor = order.Amount,
            Currency = order.Currency,
            CatalogVersion = order.CatalogVersion,
            ExpiresAt = order.ExpiresAt,
            UpdatedAt = order.UpdateTime ?? order.CreatedTime,
            Status = order.Status,
        };
    }
}

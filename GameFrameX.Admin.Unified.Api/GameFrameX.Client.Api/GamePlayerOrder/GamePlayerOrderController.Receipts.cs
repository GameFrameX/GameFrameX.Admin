using GameFrameX.Core.Localization.Errors;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Client.Api.GameRole.Services;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.Services.PayVerification;
using GameFrameX.Entity.Enum;
using System.Globalization;
using GameFrameX.Client.Api.Integrations.Payment;

namespace GameFrameX.Client.Api.GamePlayerOrder;

public partial class GamePlayerOrderController
{
    /// <summary>验真存量渠道订单。直连订单只接受受信渠道支付确认。</summary>
    [HttpPost]
    public async Task<HttpJsonResultData<GamePlayerOrderVerifyResponse>> Verify([FromBody] GamePlayerOrderVerifyRequest request, [FromServices] IPayReceiptVerifier verifier)
    {
        var scope = await RequireScopeAsync(request.UserId, request.PackageId);
        if (scope == null)
        {
            return HttpJsonResultData<GamePlayerOrderVerifyResponse>.Error((int)PaymentErrorCode.PackageIdentityRequired, ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired));
        }

        var applicationId = scope.Value;
        var service = new GamePlayerOrderReceiptService(PRepository.AsSugarClient(), _clock);
        var order = await service.FindReceiptOrderAsync(applicationId, request.PackageId, request.UserId, request.OrderId);
        if (order == null)
        {
            return HttpJsonResultData<GamePlayerOrderVerifyResponse>.Success(new GamePlayerOrderVerifyResponse
            {
                Rcode = 60,
                OrderId = request.OrderId,
                ProductId = request.ProductId ?? string.Empty,
            });
        }

        // 幂等重放：已到账订单直接回 0，不再跑验真（防重放刷发货）
        if (order.Status is GamePlayerOrderStatusEnum.Shipped or GamePlayerOrderStatusEnum.Completed)
        {
            return HttpJsonResultData<GamePlayerOrderVerifyResponse>.Success(new GamePlayerOrderVerifyResponse
            {
                Rcode = 0,
                OrderId = order.OrderId,
                ProductId = GamePayReceiptVerifier.GetProductId(order),
            });
        }
        if (order.Status == GamePlayerOrderStatusEnum.NotShipped && !string.IsNullOrWhiteSpace(order.ReceiptJson))
        {
            if (!await service.RecheckReceiptAsync(order))
            {
                return HttpJsonResultData<GamePlayerOrderVerifyResponse>.Error((int)PaymentErrorCode.PayChannelNotSupported, ErrorLocalizer.Localize(PaymentErrorCode.PayChannelNotSupported));
            }
            return await DeliverReceiptOrderAsync(order);
        }
        if (order.Status != GamePlayerOrderStatusEnum.Unpaid ||
            (request.PayChannel > 0 && order.PayChannel != request.PayChannel.ToString(CultureInfo.InvariantCulture)) ||
            (!string.IsNullOrEmpty(request.ProductId) && request.ProductId != GamePayReceiptVerifier.GetProductId(order)))
        {
            return HttpJsonResultData<GamePlayerOrderVerifyResponse>.Error((int)PaymentErrorCode.PayChannelNotSupported, ErrorLocalizer.Localize(PaymentErrorCode.PayChannelNotSupported));
        }
        //  跨订单幂等防重：同一 Apple 渠道交易号（TransactionId）已绑定其他订单并回填 ProviderTransactionId 时拒绝，
        // 防止同一笔渠道交易经 verifyReceipt / Server API 任一路径重复验真发货
        if (GamePayReceiptVerifier.MapChannelName(order.PayChannel) == "apple" && !string.IsNullOrEmpty(request.TransactionId))
        {
            var conflict = await PRepository.GetFirstAsync(x => x.ProviderTransactionId == request.TransactionId && x.Id != order.Id);
            if (conflict != null)
            {
                // 全局交易冲突仍拒绝，但不能向当前应用披露另一订单的标识。
                return HttpJsonResultData<GamePlayerOrderVerifyResponse>.Error((int)PaymentErrorCode.PayChannelNotSupported, ErrorLocalizer.Localize(PaymentErrorCode.PayChannelNotSupported));
            }
        }

        var verify = await verifier.VerifyAsync(order, request);
        if (verify.State != GamePayVerifyState.Succeeded)
        {
            LogHelper.Warning($"支付未通过验真 application={applicationId} package={order.SourcePackageId} orderKey={order.Id} sandbox={order.IsSandbox} state={verify.State}");
        }
        if (verify.State == GamePayVerifyState.Rejected)
        {
            return HttpJsonResultData<GamePlayerOrderVerifyResponse>.Error((int)verify.ErrorCode, ErrorLocalizer.Localize(verify.ErrorCode));
        }

        if (verify.State == GamePayVerifyState.Succeeded)
        {
            if (!await service.RecordReceiptAsync(order, verify))
            {
                return HttpJsonResultData<GamePlayerOrderVerifyResponse>.Error((int)PaymentErrorCode.PayChannelNotSupported, ErrorLocalizer.Localize(PaymentErrorCode.PayChannelNotSupported));
            }
            return await DeliverReceiptOrderAsync(order);
        }

        return HttpJsonResultData<GamePlayerOrderVerifyResponse>.Success(new GamePlayerOrderVerifyResponse
        {
            Rcode = 7,
            OrderId = order.OrderId,
            ProductId = request.ProductId ?? GamePayReceiptVerifier.GetProductId(order),
        });
    }

    private async Task<HttpJsonResultData<GamePlayerOrderVerifyResponse>> DeliverReceiptOrderAsync(GamePlayerOrderEntity order)
    {
        // 无服务端奖励快照的历史流水只能待核对，禁止伪造已发货状态或从上报字段推断奖励。
        if (!string.IsNullOrWhiteSpace(order.ProductId))
        {
            await SendOutGoods(order);
        }
        var settled = await PRepository.AsSugarClient().Queryable<GamePlayerOrderEntity>()
            .AnyAsync(row => row.Id == order.Id && row.ApplicationId == order.ApplicationId && row.Status == GamePlayerOrderStatusEnum.Shipped);
        return HttpJsonResultData<GamePlayerOrderVerifyResponse>.Success(new GamePlayerOrderVerifyResponse
        {
            Rcode = settled ? 0 : 7,
            OrderId = order.OrderId,
            ProductId = GamePayReceiptVerifier.GetProductId(order),
        });
    }

    /// <summary>仅更新已有渠道订单的对账信息，禁止补建订单或修改支付状态。</summary>
    [HttpPost]
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> Report([FromBody] GamePlayerOrderReportRequest request)
    {
        var scope = await RequireScopeAsync(request.UserId, request.PackageId);
        if (scope == null)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)PaymentErrorCode.PackageIdentityRequired, ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired));
        }
        var service = new GamePlayerOrderReceiptService(PRepository.AsSugarClient(), _clock);
        if (!await service.RecordReportAsync(scope.Value, request))
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)GamePlayerOrderOperationErrorCode.NotifyOrderNotFound, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.NotifyOrderNotFound));
        }
        return HttpJsonResultData<BaseOperationAckResponse>.Success();
    }

    /// <summary>请求体分包必须先与验签应用及会话绑定交叉核验，再允许玩家档案建立或订单读写。</summary>
    private async Task<long?> RequireScopeAsync(long userId, long packageId)
    {
        var package = await PaymentPackageScope.RequireAsync(this, PRepository.AsSugarClient(), packageId);
        if (package == null)
        {
            return null;
        }

        return await PlayerBusinessScope.RequireAsync(this, userId, validatedIdentity: package.Identity);
    }
}

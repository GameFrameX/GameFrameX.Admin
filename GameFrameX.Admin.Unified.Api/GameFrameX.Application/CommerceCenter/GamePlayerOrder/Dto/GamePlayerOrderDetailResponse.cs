using GameFrameX.Core.Export;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;

/// <summary>
/// 游戏支付订单输出参数
/// </summary>
// 订单直接继承持久化实体，新增支付字段默认禁止导出。
[ExplicitExport(
    nameof(Id), nameof(Status), nameof(Amount),
    nameof(AreaId), nameof(PlayerId), nameof(AccountId),
    nameof(Content), nameof(PayChannel), nameof(ProductId),
    nameof(Channel), nameof(IsSandbox), nameof(AdventureSuffix),
    nameof(OrderId), nameof(SubChannel), nameof(PlayerRegisterTime),
    nameof(CreatedTime))]
public class GamePlayerOrderDetailResponse : GamePlayerOrderEntity, IBasePageResponse<GamePlayerOrderEntity>
{
}
using GameFrameX.Core.Export;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Application.CommerceCenter.GameOrder.Dto;

/// <summary>
/// 游戏支付订单输出参数
/// </summary>
// 订单直接继承持久化实体，新增支付字段默认禁止导出。
[ExplicitExport(
    nameof(GameOrderEntity.Id), nameof(GameOrderEntity.Status), nameof(GameOrderEntity.Amount),
    nameof(GameOrderEntity.AreaId), nameof(GameOrderEntity.PlayerId), nameof(GameOrderEntity.AccountId),
    nameof(GameOrderEntity.Content), nameof(GameOrderEntity.PayChannel), nameof(GameOrderEntity.ProductId),
    nameof(GameOrderEntity.Channel), nameof(GameOrderEntity.IsSandbox), nameof(GameOrderEntity.AdventureSuffix),
    nameof(GameOrderEntity.OrderId), nameof(GameOrderEntity.SubChannel), nameof(GameOrderEntity.RoleRegisterTime),
    nameof(GameOrderEntity.CreatedTime))]
public class GameOrderResponse : GameOrderEntity, IBasePageResponse<GameOrderEntity>
{
}
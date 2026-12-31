using GameFrameX.Core.Export;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;

/// <summary>
/// 游戏支付订单输出参数
/// </summary>
// 订单直接继承持久化实体，新增支付字段默认禁止导出。
[ExplicitExport(
    nameof(GamePlayerOrderEntity.Id), nameof(GamePlayerOrderEntity.Status), nameof(GamePlayerOrderEntity.Amount),
    nameof(GamePlayerOrderEntity.AreaId), nameof(GamePlayerOrderEntity.PlayerId), nameof(GamePlayerOrderEntity.AccountId),
    nameof(GamePlayerOrderEntity.Content), nameof(GamePlayerOrderEntity.PayChannel), nameof(GamePlayerOrderEntity.ProductId),
    nameof(GamePlayerOrderEntity.Channel), nameof(GamePlayerOrderEntity.IsSandbox), nameof(GamePlayerOrderEntity.AdventureSuffix),
    nameof(GamePlayerOrderEntity.OrderId), nameof(GamePlayerOrderEntity.SubChannel), nameof(GamePlayerOrderEntity.PlayerRegisterTime),
    nameof(GamePlayerOrderEntity.CreatedTime))]
public class GamePlayerOrderDetailResponse : GamePlayerOrderEntity, IBasePageResponse<GamePlayerOrderEntity>
{
}
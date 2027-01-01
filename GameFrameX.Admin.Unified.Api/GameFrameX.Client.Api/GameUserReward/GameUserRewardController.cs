using GameFrameX.Client.Api.GamePlayer.Services;
using GameFrameX.Client.Api.GameUserReward.Dto;
using GameFrameX.Core.Service;

namespace GameFrameX.Client.Api.GameUserReward;

/// <summary>
/// 游戏玩家奖励控制器（奖励域：BLGetUserRewards / BLReceiveRewards1 自建）
/// <para>路由：POST /api/GameUserReward/{Action}（继承 BaseController 基类路由）。</para>
/// </summary>
/// <remarks>奖励键及领取 token 仅在当前应用和本人范围内判定，跨应用同名奖励互不影响。</remarks>
public class GameUserRewardController : BaseController
{
    private readonly SqlSugarRepository<GameUserRewardEntity> _rewardRepository;

    /// <summary>
    ///
    /// </summary>
    /// <param name="rewardRepository">奖励记录仓储</param>
    public GameUserRewardController(SqlSugarRepository<GameUserRewardEntity> rewardRepository)
    {
        _rewardRepository = rewardRepository;
    }

    /// <summary>
    /// 查询奖励记录状态（原 BLGetUserRewards；响应无 rcode，空数组合法）
    /// </summary>
    /// <param name="request"></param>
    /// <returns></returns>
    [HttpPost]
    public async Task<HttpJsonResultData<GameUserRewardListResponse>> GetUserRewards([FromBody] GameUserRewardListRequest request)
    {
        var applicationId = await PlayerBusinessScope.RequireAsync(this, request.UserId);
        // 只返回服务端已存在的 key（契约：查不到的 key 不返回元素，空数组合法）
        var entities = await _rewardRepository.GetListAsync(x => x.ApplicationId == applicationId && x.UserId == request.UserId && request.RewardKeys.Contains(x.RewardKey));
        var response = new GameUserRewardListResponse();
        foreach (var entity in entities)
        {
            response.Rewards.Add(new GameUserRewardResponse
            {
                Key = entity.RewardKey,
                Content = entity.Content,
                Status = entity.Status
            });
        }

        return HttpJsonResultData<GameUserRewardListResponse>.Success(response);
    }

    /// <summary>
    /// 领取奖励（原 BLReceiveRewards1；Rcode 仅允许 0/1/2，token 同重放同结果）
    /// </summary>
    /// <param name="request"></param>
    /// <returns></returns>
    [HttpPost]
    public async Task<HttpJsonResultData<GameUserRewardReceiveResponse>> ReceiveRewards([FromBody] GameUserRewardReceiveRequest request)
    {
        var applicationId = await PlayerBusinessScope.RequireAsync(this, request.UserId);
        var entity = await _rewardRepository.GetFirstAsync(x => x.ApplicationId == applicationId && x.UserId == request.UserId && x.RewardKey == request.Key);
        if (entity == null)
        {
            // 无记录（check_exist=0 问卷/mail 允许创建；check_exist=1 的 op_cp 记录自建模型下也无预建路径，
            // 统一创建 + rcode 0——客户端发奖用本地任务配置，不受服务端 content 影响）
            entity = new GameUserRewardEntity
            {
                ApplicationId = applicationId,
                UserId = request.UserId,
                RewardKey = request.Key,
                Status = 1,
                LastToken = request.Token,
                ReceivedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                Name = request.Key
            };
            try
            {
                await _rewardRepository.InsertAsync(entity);
                return HttpJsonResultData<GameUserRewardReceiveResponse>.Success(new GameUserRewardReceiveResponse { Rcode = 0 });
            }
            catch
            {
                // 并发首次领取只能复用同应用的唯一记录，不能覆盖已获胜的 token。
                entity = await _rewardRepository.GetFirstAsync(x => x.ApplicationId == applicationId && x.UserId == request.UserId && x.RewardKey == request.Key);
                if (entity == null)
                {
                    throw;
                }
            }
        }

        if (entity.Status == 1)
        {
            // token 幂等：同 token 重放返回首次结果 0（客户端响应丢失重试时补发本地奖励；
            // 返回 1 会让客户端跳过发奖造成丢奖）；换新 token 才是真正的重复领取 → 1
            var rcode = entity.LastToken == request.Token ? 0 : 1;
            return HttpJsonResultData<GameUserRewardReceiveResponse>.Success(new GameUserRewardReceiveResponse { Rcode = rcode });
        }

        var receivedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var updated = await _rewardRepository.Context.Updateable<GameUserRewardEntity>()
            .SetColumns(x => new GameUserRewardEntity { Status = 1, LastToken = request.Token, ReceivedAt = receivedAt })
            .Where(x => x.Id == entity.Id && x.ApplicationId == applicationId && x.Status == 0)
            .ExecuteCommandAsync();
        if (updated > 0)
        {
            return HttpJsonResultData<GameUserRewardReceiveResponse>.Success(new GameUserRewardReceiveResponse { Rcode = 0 });
        }

        var received = await _rewardRepository.GetFirstAsync(x => x.Id == entity.Id && x.ApplicationId == applicationId);
        return HttpJsonResultData<GameUserRewardReceiveResponse>.Success(new GameUserRewardReceiveResponse { Rcode = received?.LastToken == request.Token ? 0 : 1 });
    }
}
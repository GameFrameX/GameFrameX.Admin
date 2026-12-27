using GameFrameX.Application.NoticeCenter.GameMail.Dto;
using GameFrameX.Application.ServerCenter;
using GameFrameX.Core.Job;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Http.Extension;
using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Foundation.Json;
using Microsoft.Extensions.Logging;
using GameFrameX.Core.Service.Application;
using GameFrameX.Application.GmCenter;
using GameFrameX.Application.NoticeCenter.GameMail;

// 游戏内邮件定时投递任务（调度合一：解除自单仓整合以来的整体块注释，并把执行体移植到当前 API 面）。
// 注意：本类不是 Admin API 控制器（不继承 BaseService），经 Startup 显式注册进 DI，
// 由 GameTimeJobDispatchJob 按业务定时任务 cron 到期触发——继承 BaseService 会被动态 API
// 发现成控制器并撞上 AdminActionStyle / EndpointGolden / ParameterShape 守护测试。
// 命名规范化（2026-11）：原类名 EmailTask 与平台真邮件系统（Platform/Email、GameFrameX.Email.Smtp/TencentSes）
// 撞词根且名不副实——本任务投递的是游戏内邮件（GameMailEntity → Fulfillment post_mail），按 GameMail 域改名。
namespace GameFrameX.Application.Platform.Job;

/// <summary>
/// 游戏内邮件定时投递任务，从已授权的异步流上下文获取应用、发起账号与邮件，不使用全局缓存传参。
/// </summary>
public class GameMailDeliveryJob : IScheduleJob
{
    private readonly ILogger<GameMailDeliveryJob> _logger;
    private readonly HttpClient _httpClientFactory;
    private readonly SqlSugarRepository<GameMailEntity> _mailRepository;
    private readonly SqlSugarRepository<GameAreaEntity> _gameAreaEntityRepository;
    private readonly SqlSugarRepository<GameRoleEntity> _gameRoleEntityRepository;

    public GameMailDeliveryJob(ILogger<GameMailDeliveryJob> logger, SqlSugarRepository<GameMailEntity> mailRepository, SqlSugarRepository<GameAreaEntity> systemGameAreaEntity, SqlSugarRepository<GameRoleEntity> systemGameRoleEntity, HttpClient httpClientFactory)
    {
        _mailRepository = mailRepository;
        _gameAreaEntityRepository = systemGameAreaEntity;
        _gameRoleEntityRepository = systemGameRoleEntity;
        _logger = logger;
        _httpClientFactory = httpClientFactory;
    }

    /// <summary>
    /// 执行前再次核对邮件、区服和全部收件角色归属，撤权或混合应用时不发送。
    /// </summary>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    public async Task<Task> ExecuteAsync(CancellationToken cancellationToken)
    {
        var execution = ApplicationExecutionContext.Current
                        ?? throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        var applicationId = await RequireDeliveryAsync(execution);
        var mailId = execution.MailId;
        if (mailId <= 0) { return Task.CompletedTask; }
        _logger.LogInformation("GameMailDeliveryJob 执行时间: {ExecutionTime}, MailId: {MailId}", DateTime.Now, mailId);

        // 已发送可正常结束；发送中和未知结果必须保留待核对，不能当成成功清理任务。
        var gameMailEntity = await _mailRepository.GetSingleAsync(u => u.Id == mailId && u.ApplicationId == applicationId && u.IsDeleted == false, cancellationToken)
                             ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        if (gameMailEntity.Status == GameMailStatus.Sent) { return Task.CompletedTask; }
        if (gameMailEntity.Status != GameMailStatus.Draft)
            { throw BusinessError.Oh(MailCampaignErrorCode.StateOperationForbidden); }

        var gameAreaEntity = await _gameAreaEntityRepository.GetSingleAsync(u => u.Id == gameMailEntity.AreaId && u.IsDeleted == false, cancellationToken)
                             ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        ApplicationMutationGuard.RequireSameApplication(applicationId, gameMailEntity.ApplicationId);
        ApplicationMutationGuard.RequireSameApplication(applicationId, gameAreaEntity.ApplicationId);
        List<long> playerIdArray;

        // 如果不是全区发的获取角色列表
        if (gameMailEntity.IsAllPost)
        {
            playerIdArray = _gameRoleEntityRepository.AsQueryable()
                                                    .Where(u => gameMailEntity.AreaId == u.AreaId && u.IsDeleted == false)
                                                    .ToList(m => m.Id);
        }
        else
        {
            var playerIdList = JsonHelper.Deserialize<List<string>>(gameMailEntity.PlayerIdListJson);
            playerIdArray = _gameRoleEntityRepository.AsQueryable()
                                                    .Where(u => gameMailEntity.AreaId == u.AreaId && u.IsDeleted == false && playerIdList.Contains(u.Id.ToString()))
                                                    .ToList(m => m.Id);
            if (playerIdArray.Count != playerIdList.Distinct().Count())
                { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        }

        var reqPostMailRequest = new PostMailRequest
        {
            Roles = playerIdArray,
            Title = gameMailEntity.Title,
            SubTitle = gameMailEntity.SubTitle ?? "",
            Content = gameMailEntity.Body,
            PostType = gameMailEntity.IsAllPost,
            ExpirationTime = gameMailEntity.ExpirationTime,
            MailType = gameMailEntity.MailType,
        };
        await OperationsApplicationReferences.ItemsAsync(_mailRepository.Context, gameMailEntity.AttachmentsJson, applicationId);
        if (!gameMailEntity.AttachmentsJson.IsNullOrEmpty())
        {
            // 发送邮件
            var items = JsonHelper.Deserialize<List<GamePropItem>>(gameMailEntity.AttachmentsJson);
            reqPostMailRequest.Items = items;
            foreach (var gamePropItemEntity in reqPostMailRequest.Items)
            {
                gamePropItemEntity.Id = gamePropItemEntity.ItemId;
            }
        }

        await ClaimCurrentInstructionAsync(execution, gameMailEntity);
        var content = await _httpClientFactory.PostJsonToStringAsync(GameServerEndpointUrlBuilder.Build(gameAreaEntity, GameServerEndpointKindEnum.Fulfillment, "post_mail"), reqPostMailRequest, cancellationToken);
        var resultData = content.ToHttpJsonResult<PostMailResponse>();
        if (resultData.IsSuccess)
        {
            await GameMailDeliveryClaim.CompleteAsync(_mailRepository.Context, gameMailEntity);
        }
        else
        {
            _logger.LogError("发送邮件失败: {Message}", resultData.Message);
            throw BusinessError.Oh(MailCampaignErrorCode.ServerCallFailed, new { resultData.Message });
        }

        return Task.CompletedTask;
    }

    /// <summary>在同一事务读取调度指令快照并登记、重验实际提交者并认领邮件；指令在认领提交前被改写则冲突重试并重新校验，成功认领后才向区服提交。</summary>
    private async Task ClaimCurrentInstructionAsync(ApplicationExecutionContext execution, GameMailEntity mail)
    {
        var db = _mailRepository.Context;
        var claimed = await GameMailDeliveryClaim.TryClaimAsync(db, mail, async () =>
        {
            if (execution.JobId.HasValue)
            {
                // 指令行快照登记到认领事务：提交前以版本条件确认指令未被并发改写。
                var instruction = await RowVersionGuard.ReadAsync<GameTimeJobEntity>(db, execution.JobId.Value);
                if (instruction != null) { ParentSnapshots.Track(instruction); }
            }
            await RequireDeliveryAsync(execution);
        });
        if (!claimed) { throw BusinessError.Oh(MailCampaignErrorCode.StateOperationForbidden); }
    }

    private Task<long> RequireDeliveryAsync(ApplicationExecutionContext execution) => execution.JobId.HasValue
        ? GameTimeJobDispatchJob.RequireCurrentInstructionAsync(_mailRepository.Context, execution)
        : ApplicationMutationGuard.RequireAsync(_mailRepository.Context, "api/gameMail/send", execution.ApplicationId, execution.UserId);

    /// <summary>具体处理逻辑</summary>
    /// <param name="context">作业执行前上下文</param>
    /// <param name="stoppingToken">取消任务 Token</param>
    /// <returns><see cref="T:System.Threading.Tasks.Task" /></returns>
    public Task ExecuteAsync(JobExecutingContext context, CancellationToken stoppingToken)
    {
        return ExecuteAsync(stoppingToken);
    }
}

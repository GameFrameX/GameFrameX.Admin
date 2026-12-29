using GameFrameX.Foundation.Json;
using GameFrameX.Core.Service.Application;
using System.ComponentModel;
using GameFrameX.Application.ClientDelivery.AppScope;
using GameFrameX.Application.ClientDelivery.GameAppRemoteConfig.Dto;
using GameFrameX.Application.GmCenter.LiveOps.Dispatch;
using GameFrameX.Application.GmCenter.LiveOps.Dispatch.Dto;
using GameFrameX.Entity.Game.Online;
using GameFrameX.Entity.Business.Game.App;

namespace GameFrameX.Application.ClientDelivery.GameAppRemoteConfig;

/// <summary>
/// 远程配置管理服务
/// </summary>
[ApiDescriptionSettings(ClientConst.GroupName, Order = 100)]
public class GameAppRemoteConfigService : GenericCrudService<Entity.Business.Game.RemoteConfig.GameAppRemoteConfigEntity, AddGameAppRemoteConfigRequest, UpdateGameAppRemoteConfigRequest, GameAppRemoteConfigResponse, PageGameAppRemoteConfigRequest>
{
    private readonly SqlSugarRepository<GameAppPackageEntity> _packageRepository;
    private readonly IOnlineLiveOpsDispatchService _dispatchService;

    public GameAppRemoteConfigService(SqlSugarRepository<Entity.Business.Game.RemoteConfig.GameAppRemoteConfigEntity> repository,
        SqlSugarRepository<GameAppPackageEntity> packageRepository,
        IOnlineLiveOpsDispatchService dispatchService) : base(repository)
    {
        _packageRepository = packageRepository;
        _dispatchService = dispatchService;
    }

    /// <summary>
    /// 构建分页查询条件
    /// </summary>
    protected override ISugarQueryable<GameAppRemoteConfigResponse> BuildPageQuery(PageGameAppRemoteConfigRequest input)
    {
        var searchKey = input.SearchKey?.Trim() ?? string.Empty;
        var channel = input.Channel?.Trim() ?? string.Empty;
        var content = input.Content?.Trim() ?? string.Empty;
        var checkResourceUrl = input.CheckResourceUrl?.Trim() ?? string.Empty;
        var checkAppVersionUrl = input.CheckAppVersionUrl?.Trim() ?? string.Empty;
        var platform = input.Platform?.Trim() ?? string.Empty;
        var appVersion = input.AppVersion?.Trim() ?? string.Empty;
        var package = input.Package?.Trim() ?? string.Empty;
        var language = input.Language?.Trim() ?? string.Empty;
        var createUserName = input.CreatedName?.Trim() ?? string.Empty;
        var updateUserName = input.UpdatedName?.Trim() ?? string.Empty;
        var description = input.Description?.Trim() ?? string.Empty;
        return Repository.AsQueryable()
                         .WhereIF(!string.IsNullOrEmpty(searchKey), u =>
                                      u.Channel.Contains(searchKey)
                                      || u.Content.Contains(searchKey)
                                      || u.CheckResourceUrl.Contains(searchKey)
                                      || u.CheckAppVersionUrl.Contains(searchKey)
                                      || u.Platform.Contains(searchKey)
                                      || u.AppVersion.Contains(searchKey)
                                      || u.Package.Contains(searchKey)
                                      || u.Language.Contains(searchKey)
                                      || (u.CreatedName ?? string.Empty).Contains(searchKey)
                                      || (u.UpdatedName ?? string.Empty).Contains(searchKey)
                                      || u.Description.Contains(searchKey)
                         )
                         .WhereIF(!string.IsNullOrEmpty(channel), u => u.Channel.Contains(channel))
                         .WhereIF(!string.IsNullOrEmpty(content), u => u.Content.Contains(content))
                         .WhereIF(!string.IsNullOrEmpty(checkResourceUrl), u => u.CheckResourceUrl.Contains(checkResourceUrl))
                         .WhereIF(!string.IsNullOrEmpty(checkAppVersionUrl), u => u.CheckAppVersionUrl.Contains(checkAppVersionUrl))
                         .WhereIF(!string.IsNullOrEmpty(platform), u => u.Platform.Contains(platform))
                         .WhereIF(!string.IsNullOrEmpty(appVersion), u => u.AppVersion.Contains(appVersion))
                         .WhereIF(!string.IsNullOrEmpty(package), u => u.Package == package)
                         .WhereIF(!string.IsNullOrEmpty(language), u => u.Language.Contains(language))
                         .WhereIF(!string.IsNullOrEmpty(createUserName), u => (u.CreatedName ?? string.Empty).Contains(createUserName))
                         .WhereIF(!string.IsNullOrEmpty(updateUserName), u => (u.UpdatedName ?? string.Empty).Contains(updateUserName))
                         .WhereIF(!string.IsNullOrEmpty(description), u => u.Description.Contains(description))

                         .Select<GameAppRemoteConfigResponse>();
    }

    /// <summary>
    /// 新增前：校验包名作用域 + 从 ModeContents 解析 Content
    /// </summary>
    protected override async Task OnAddingAsync(AddGameAppRemoteConfigRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameAppRemoteConfig/add");
        await PackageScopeValidator.ValidateAsync(input.Package, _packageRepository.AsQueryable().Where(u => u.ApplicationId == applicationId));
        ValidateDeliveryFields(input);
        ResolveContentFromMode(input);
        // 编辑页允许空描述，模式内容也可以推导 Content；仅拒绝最终无法写入非空列的 null。
        if (input.Channel == null || input.Platform == null || input.AppVersion == null || input.Package == null
            || input.Language == null || input.CheckResourceUrl == null || input.CheckAppVersionUrl == null
            || input.Content == null || input.AotCodeList == null || input.Description == null)
            { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed); }
    }

    /// <summary>
    /// 更新前：校验包名作用域 + 从 ModeContents 解析 Content
    /// </summary>
    protected override async Task OnUpdatingAsync(UpdateGameAppRemoteConfigRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameAppRemoteConfig/update");
        var existing = await Repository.GetFirstAsync(u => u.Id == input.Id);
        if (existing == null)
        {
            throw BusinessError.Oh(CommonErrorCode.RecordNotFound);
        }

        await PackageScopeValidator.ValidateAsync(input.Package, _packageRepository.AsQueryable().Where(u => u.ApplicationId == applicationId));
        ValidateDeliveryFields(input);
        ResolveContentFromMode(input);
    }



    /// <summary>
    /// 校验记录级投放字段，避免非法灰度比例或白名单 JSON 写入配置事实源。
    /// </summary>
    private static void ValidateDeliveryFields<T>(T input) where T : class
    {
        var rolloutPercentProp = typeof(T).GetProperty(nameof(GameAppRemoteConfigEditRequest.RolloutPercent));
        if (rolloutPercentProp?.GetValue(input) is int rolloutPercent && (rolloutPercent < 0 || rolloutPercent > 100))
        {
            throw BusinessError.Oh("灰度比例必须在 0 到 100 之间");
        }

        var whitelistProp = typeof(T).GetProperty(nameof(GameAppRemoteConfigEditRequest.DeviceWhitelistJson));
        var whitelistJson = whitelistProp?.GetValue(input) as string;
        if (string.IsNullOrWhiteSpace(whitelistJson))
        {
            whitelistProp?.SetValue(input, null);
            return;
        }

        try
        {
            using (var doc = JsonDocument.Parse(whitelistJson))
            {
                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                {
                    throw BusinessError.Oh("设备白名单必须是合法 JSON 数组");
                }
            }
        }
        catch (JsonException)
        {
            throw BusinessError.Oh("设备白名单必须是合法 JSON 数组");
        }

        whitelistProp?.SetValue(input, whitelistJson.Trim());
    }

    /// <summary>
    /// 从 ModeContents 中提取当前激活模式的内容写入 Content
    /// </summary>
    private static void ResolveContentFromMode<T>(T input) where T : class
    {
        var modeContentsProp = typeof(T).GetProperty(nameof(GameAppRemoteConfigEditRequest.ModeContents));
        var activeModeCodeProp = typeof(T).GetProperty(nameof(GameAppRemoteConfigEditRequest.ActiveModeCode));
        var contentProp = typeof(T).GetProperty(nameof(GameAppRemoteConfigEditRequest.Content));

        if (modeContentsProp == null || activeModeCodeProp == null || contentProp == null)
        {
            return;
        }

        var modeContents = modeContentsProp.GetValue(input) as string;
        if (string.IsNullOrEmpty(modeContents))
        {
            return;
        }

        var activeModeCode = activeModeCodeProp.GetValue(input) as string ?? "formal";
        activeModeCodeProp.SetValue(input, activeModeCode);

        Dictionary<string, JsonElement>? dict;
        try
        {
            dict = JsonHelper.Deserialize<Dictionary<string, JsonElement>>(modeContents, JsonSerializerOptions.Default);
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            throw BusinessError.Oh("模式内容必须是合法 JSON 对象");
        }

        if (dict?.TryGetValue(activeModeCode, out var activeContent) == true)
        {
            if (activeContent.ValueKind != JsonValueKind.Object)
            {
                throw BusinessError.Oh("当前模式内容必须是 JSON 对象");
            }

            contentProp.SetValue(input, activeContent.GetRawText());
        }
    }

    /// <summary>
    /// 经 Online 统一下发当前远程配置（来源 change C343 / vault:C8 S7.7）：转调 OnlineLiveOpsDispatchService 单一入口（publishRemoteConfig 通道），
    /// 来源类型固定注入 RemoteConfig，存在性 / 区服校验在单一入口完成。
    /// </summary>
    [HttpPost("dispatchOnline")]
    [ApiDescriptionSettings(Name = "DispatchOnline")]
    [DisplayName("经Online统一下发")]
    public async Task<OnlineLiveOpsDispatchResponse> DispatchOnlineAsync(OnlineLiveOpsSourceDispatchRequest input)
    {
        await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameAppRemoteConfig/dispatchOnline");
        return await _dispatchService.DispatchAsync(new OnlineLiveOpsDispatchRequest
        {
            Source = LiveOpsSourceKind.RemoteConfig,
            BusinessKey = input.BusinessKey,
            ServerId = input.ServerId,
            SegmentId = input.SegmentId,
            Reason = input.Reason,
        });
    }
}
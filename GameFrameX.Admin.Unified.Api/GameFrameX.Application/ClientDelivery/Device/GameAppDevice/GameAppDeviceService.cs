using GameFrameX.Core.Service.Application;
using GameFrameX.Application.ClientDelivery.Device.GameAppDevice.Dto;
using GameFrameX.Entity.Business.Device;

namespace GameFrameX.Application.ClientDelivery.Device.GameAppDevice;

/// <summary>
/// 设备码服务。
/// <para>机器码 DeviceUniqueIdentifier 在应用内唯一；停用记录仍占有本应用的机器码。</para>
/// </summary>
[ApiDescriptionSettings(Order = 100)]
public class GameAppDeviceService : GenericCrudSelectService<GameAppDeviceEntity, AddGameAppDeviceRequest, UpdateGameAppDeviceRequest, GameAppDeviceResponse, GameAppDeviceRequest>
{

    /// <summary>
    /// 设备码服务
    /// </summary>
    /// <param name="repository"></param>
    public GameAppDeviceService(SqlSugarRepository<GameAppDeviceEntity> repository)
        : base(repository)
    {
    }

    /// <summary>
    /// 新增前校验：机器码在当前应用的未软删记录内唯一。
    /// </summary>
    protected override async Task OnAddingAsync(AddGameAppDeviceRequest input)
    {
        await EnsureDeviceUniqueIdentifierUniqueAsync(input.DeviceUniqueIdentifier, null);
    }

    /// <summary>
    /// 更新前：校验记录存在；机器码唯一性排除自身。
    /// </summary>
    protected override async Task OnUpdatingAsync(UpdateGameAppDeviceRequest input)
    {
        var existing = await Repository.GetFirstAsync(u => u.Id == input.Id);
        if (existing == null)
        {
            throw BusinessError.Oh(CommonErrorCode.RecordNotFound);
        }

        await EnsureDeviceUniqueIdentifierUniqueAsync(input.DeviceUniqueIdentifier, input.Id);
    }

    /// <summary>
    /// 分页仅读取本应用设备；设备分组筛选也必须由同应用的有效父记录限定。
    /// </summary>
    protected override ISugarQueryable<GameAppDeviceResponse> BuildPageQuery(GameAppDeviceRequest input)
    {
        return Repository.AsQueryable()
                         .Where(u => u.IsDeleted == false)
                         .WhereIF(input.GroupId > 0,
                                  u => SqlFunc.Subqueryable<GameAppDeviceGroupEntity>()
                                      .Where(group => group.Id == input.GroupId.Value && group.ApplicationId == u.ApplicationId && group.IsDeleted == false).Any())
                         .WhereIF(input.GroupId > 0,
                                  u => SqlFunc.Subqueryable<GameAppDeviceGroupRelationEntity>()
                                            .Where(r => r.DeviceId == u.Id && r.DeviceGroupId == input.GroupId.Value)
                                            .Any())
                         .WhereIF(!string.IsNullOrWhiteSpace(input.SearchKey),
                                  u => (u.Name ?? string.Empty).Contains((input.SearchKey ?? string.Empty).Trim()))
                         .Select<GameAppDeviceResponse>();
    }

    /// <summary>
    /// 获取主库选择器列表。
    /// </summary>
    [HttpPost(CrudActionRoutes.Select)]
    [ApiDescriptionSettings(Name = "Select")]
    [DisplayName("查询应用设备选项")]
    public override async Task<List<BaseSelectPageResponse>> SelectAsync(BaseSelectPageRequest input)
    {
        var applicationId = await ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameAppDevice/select");
        var searchKey = input.SearchKey?.Trim() ?? string.Empty;
        var query = await Repository.AsQueryable()
                                    .Where(u => u.ApplicationId == applicationId)
                                    .Where(u => u.IsDeleted == false)
                                    .WhereIF(!string.IsNullOrWhiteSpace(searchKey), u =>
                                                 (u.Name ?? string.Empty).Contains(searchKey))
                                    .Take(100)
                                    .ToListAsync();
        var list = new List<BaseSelectPageResponse>(query.Count);
        list.AddRange(query.Select(ts => new BaseSelectPageResponse { Id = ts.Id, Value = ts.Name ?? string.Empty, Label = ts.Description ?? string.Empty, }));
        return list;
    }

    /// <summary>
    /// 校验机器码在当前应用内唯一，停用不释放机器码。
    /// </summary>
    private async Task EnsureDeviceUniqueIdentifierUniqueAsync(string? deviceUniqueIdentifier, long? excludeId)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context,
            excludeId.HasValue ? "api/gameAppDevice/update" : "api/gameAppDevice/add");
        if (string.IsNullOrWhiteSpace(deviceUniqueIdentifier))
        {
            return;
        }

        var exists = excludeId.HasValue
                         ? await Repository.AsQueryable().ClearFilter().AnyAsync(u => u.ApplicationId == applicationId && u.IsDeleted == false && u.DeviceUniqueIdentifier == deviceUniqueIdentifier && u.Id != excludeId.Value)
                         : await Repository.AsQueryable().ClearFilter().AnyAsync(u => u.ApplicationId == applicationId && u.IsDeleted == false && u.DeviceUniqueIdentifier == deviceUniqueIdentifier);
        if (exists)
        {
            throw BusinessError.Oh("机器码已存在");
        }
    }
}
using GameFrameX.Core.Authorization;
using GameFrameX.Application.Platform.Dictionary.Dto;
using GameFrameX.Entity.Global;

namespace GameFrameX.Application.Platform.Dictionary;

/// <summary>
/// 系统字典值服务
/// </summary>
[PlatformScoped]
[ApiDescriptionSettings(Order = 420)]
public class GlobalDictionaryDataService : BaseService<GlobalDictionaryDataEntity>
{
    public GlobalDictionaryDataService(SqlSugarRepository<GlobalDictionaryDataEntity> globalDictionaryDataRepository)
        : base(globalDictionaryDataRepository)
    {
    }

    /// <summary>
    /// 获取字典值分页列表
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [DisplayName("获取字典值分页列表")]
    [ApiDescriptionSettings(Name = "Page")]
    public async Task<SqlSugarPagedList<GlobalDictionaryDataResponse>> PageAsync(PageDictionaryDataRequest input)
    {
        if (input.DictionaryTypeId <= 0)
        {
            throw BusinessError.Oh(DictionaryErrorCode.DictionaryTypeNotFound);
        }

        var code = input.Code?.Trim() ?? string.Empty;
        var value = input.Value?.Trim() ?? string.Empty;
        return await Repository.AsQueryable()
                                       .Where(u => u.DictionaryTypeId == input.DictionaryTypeId)
                                       .WhereIF(!string.IsNullOrEmpty(code), u => u.Code.Contains(code))
                                       .WhereIF(!string.IsNullOrEmpty(value), u => u.Value.Contains(value))
                                       .OrderBy(u => new { u.OrderNo, u.Code, })
                                       .Select<GlobalDictionaryDataResponse>()
                                       .ToPagedListAsync(input.Page, input.PageSize);
    }

    /// <summary>
    /// 获取字典值列表
    /// </summary>
    /// <returns></returns>
    [DisplayName("获取字典值列表")]
    [ApiDescriptionSettings(Name = "GetList")]
    public async Task<List<GlobalDictionaryDataResponse>> GetListAsync([FromQuery] GetDataDictionaryDataRequest input)
    {
        return await GetDictionaryDataListByDictionaryTypeIdAsync(input.DictionaryTypeId);
    }

    /// <summary>
    /// 增加字典值
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [ApiDescriptionSettings(Name = "Add")]
    [HttpPost]
    [DisplayName("增加字典值")]
    public async Task AddDictionaryDataAsync(AddDictionaryDataRequest input)
    {
        await ValidateDictionaryDataAsync(input, null);
        await Repository.InsertAsync(input.Adapt<GlobalDictionaryDataEntity>());
    }

    /// <summary>
    /// 更新字典值
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [ApiDescriptionSettings(Name = "Update")]
    [HttpPost]
    [DisplayName("更新字典值")]
    public async Task UpdateDictionaryDataAsync(UpdateDictionaryDataRequest input)
    {
        var entity = await RequireDictionaryDataAsync(input.Id);
        await ValidateDictionaryDataAsync(input, input.Id);
        input.Adapt(entity);
        await Repository.Context.UpdateWithOptimisticLockAsync(entity);
    }

    private async Task<GlobalDictionaryDataEntity> RequireDictionaryDataAsync(long identifier)
    {
        return await Repository.GetFirstAsync(row => row.Id == identifier)
            ?? throw BusinessError.Oh(DictionaryErrorCode.DictionaryDataNotFound);
    }

    private async Task ValidateDictionaryDataAsync(AddDictionaryDataRequest input, long? excludedIdentifier)
    {
        await EnsureDictionaryTypeExistsAsync(input.DictionaryTypeId);
        var query = Repository.AsQueryable()
            .Where(row => row.Code == input.Code && row.DictionaryTypeId == input.DictionaryTypeId);
        if (excludedIdentifier.HasValue)
        {
            var identifier = excludedIdentifier.Value;
            query = query.Where(row => row.Id != identifier);
        }
        if (await query.AnyAsync())
        {
            throw BusinessError.Oh(DictionaryErrorCode.DictionaryDataAlreadyExists);
        }
    }

    private async Task EnsureDictionaryTypeExistsAsync(long dictionaryTypeId)
    {
        if (dictionaryTypeId <= 0 || !await Repository.Context.Queryable<GlobalDictionaryTypeEntity>()
                .AnyAsync(u => u.Id == dictionaryTypeId))
        {
            throw BusinessError.Oh(DictionaryErrorCode.DictionaryTypeNotFound);
        }
    }

    /// <summary>
    /// 删除字典值
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [ApiDescriptionSettings(Name = "Delete")]
    [HttpPost]
    [DisplayName("删除字典值")]
    public async Task DeleteDictionaryDataAsync(DeleteDictionaryDataRequest input)
    {
        var dictionaryData = await RequireDictionaryDataAsync(input.Id);

        await Repository.DeleteAsync(dictionaryData);
    }

    /// <summary>
    /// 获取字典值详情
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [DisplayName("获取字典值详情")]
    [ApiDescriptionSettings(Name = "GetDetail")]
    public async Task<GlobalDictionaryDataResponse> GetDetailAsync([FromQuery] DictionaryDataRequest input)
    {
        return (await InnerGetAsync(input))?.Adapt<GlobalDictionaryDataResponse>();
    }

    /// <summary>
    /// 修改字典值状态
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [DisplayName("修改字典值状态")]
    [ApiDescriptionSettings(Name = "SetStatus")]
    public async Task SetStatusAsync(DictionaryDataRequest input)
    {
        var dictionaryData = await RequireDictionaryDataAsync(input.Id);

        dictionaryData.IsEnabled = input.IsEnabled;
        await Repository.Context.UpdateWithOptimisticLockAsync(dictionaryData);
    }

    /// <summary>
    /// 根据字典类型Id获取字典值集合
    /// </summary>
    /// <param name="dictionaryTypeId"></param>
    /// <returns></returns>
    [NonAction]
    public async Task<List<GlobalDictionaryDataResponse>> GetDictionaryDataListByDictionaryTypeIdAsync(long dictionaryTypeId)
    {
        return await Repository.AsQueryable()
                                       .Where(u => u.DictionaryTypeId == dictionaryTypeId)
                                       .OrderBy(u => new { u.OrderNo, u.Code, })
                                       .Select<GlobalDictionaryDataResponse>()
                                       .ToListAsync();
    }

    /// <summary>
    /// 根据字典类型编码获取字典值集合
    /// </summary>
    /// <param name="code"></param>
    /// <returns></returns>
    [AllowAnonymous]
    [DisplayName("根据字典类型编码获取字典值集合")]
    [ApiDescriptionSettings(Name = "GetDataList")]
    public async Task<List<GlobalDictionaryDataResponse>> GetDataListAsync(string code)
    {
        return await QueryByCodeAsync(code, true, true);
    }

    /// <summary>
    /// 根据查询条件获取字典值集合
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [AllowAnonymous]
    [DisplayName("根据查询条件获取字典值集合")]
    [ApiDescriptionSettings(Name = "GetDataList")]
    public async Task<List<GlobalDictionaryDataResponse>> GetDataListAsync([FromQuery] QueryDictionaryDataRequest input)
    {
        return await QueryByCodeAsync(input.Code, input.IsEnabled, false);
    }

    private async Task<List<GlobalDictionaryDataResponse>> QueryByCodeAsync(string code, bool? enabled, bool requireEnabledType)
    {
        var query = Repository.Context.Queryable<GlobalDictionaryTypeEntity>()
            .LeftJoin<GlobalDictionaryDataEntity>((type, data) => type.Id == data.DictionaryTypeId)
            .Where((type, data) => type.Code == code)
            .WhereIF(requireEnabledType, (type, data) => type.IsEnabled == true);
        if (enabled.HasValue)
        {
            var status = enabled.Value;
            query = query.Where((type, data) => data.IsEnabled == status);
        }
        var list = await query.OrderBy((type, data) => new { data.OrderNo, data.Code })
            .Select((type, data) => data).ToListAsync();
        return list.Adapt<List<GlobalDictionaryDataResponse>>();
    }

    /// <summary>
    /// 根据字典类型Id删除字典值
    /// </summary>
    /// <param name="dictionaryTypeId"></param>
    /// <returns></returns>
    [NonAction]
    [ApiDescriptionSettings(Name = "DeleteDictionaryData")]
    public async Task DeleteDictionaryDataAsync(long dictionaryTypeId)
    {
        await Repository.DeleteAsync(u => u.DictionaryTypeId == dictionaryTypeId);
    }
}

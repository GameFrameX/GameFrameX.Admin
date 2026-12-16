using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Base;
using GameFrameX.Entity.Base;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using GameFrameX.Core.SqlSugar;

namespace GameFrameX.Core.Tests.Authorization.Fixtures;

/// <summary>
/// 契约解析测试夹具的入口类型：本文件内的接口与服务只用于反射级测试，不实现 Admin 控制器接口，不会进入任何宿主的端点目录。
/// </summary>
internal static class AuthorizationContractFixtures
{
}

public interface IPlatformContract
{
    [PlatformScoped]
    void Query();
}

public interface IAuthenticatedContract
{
    [AuthenticatedOnly]
    void Query();
}

public interface IReadContract
{
    [ApplicationReadAction]
    void Query();
}

public interface ILeft : IReadContract
{
}

public interface IRight : IReadContract
{
}

/// <summary>菱形接口且接口无标记：可唯一解析。</summary>
public interface IPlainLeft
{
    void Query();
}

public interface IPlainRight : IPlainLeft
{
}

public class PlainDiamondService : IPlainLeft, IPlainRight
{
    public void Query()
    {
    }
}

/// <summary>菱形接口：同一接口声明经两条路径到达，只计一次。</summary>
public class DiamondService : ILeft, IRight
{
    public void Query()
    {
    }
}

/// <summary>两个不兼容接口：同一实现上两种身份要求，无法唯一解析。</summary>
public class IncompatibleService : IPlatformContract, IAuthenticatedContract
{
    public void Query()
    {
    }
}

public class HidingBase
{
    [ApplicationReadAction]
    public virtual void Read()
    {
    }

    [NonAction]
    public void Helper()
    {
    }

    public static void StaticHelper()
    {
    }
}

/// <summary>隐藏方法：new 不并入虚方法链，不继承基类标记。</summary>
public class HidingService : HidingBase
{
    public new void Read()
    {
    }
}

public class OverloadService
{
    [ApplicationReadAction]
    public void Read(string key)
    {
    }

    public void Read()
    {
    }
}

public class IndependentSameNameService
{
    public void GetAsync()
    {
    }
}

public class ExclusiveService
{
    [AllowAnonymous]
    [AuthenticatedOnly]
    public void Both()
    {
    }
}

public class ReadWithMixedService
{
    [ApplicationReadAction]
    [MixedScoped]
    public void Query()
    {
    }
}

public class NoContractService
{
    public void Do()
    {
    }
}

public class OpenGenericService<TEntity> where TEntity : EntityBasic, new()
{
    public void Do()
    {
    }
}

public sealed class RenamedSelectEntity : EntityBasic, global::GameFrameX.Foundation.Orm.Entity.Filter.ISelectFilter
{
    public string? Name { get; set; }

    public string? Description { get; set; }
}

public class RenamedSelectService : GenericCrudSelectService<RenamedSelectEntity, global::GameFrameX.Core.BaseInputOutput.BaseAddRequest, global::GameFrameX.Core.BaseInputOutput.ICrudUpdateRequest, RenamedSelectEntity, global::GameFrameX.Core.BaseInputOutput.BasePageRequest>
{
    public RenamedSelectService(SqlSugarRepository<RenamedSelectEntity> repository) : base(repository)
    {
    }

    [HttpPost("lookup")]
    public override Task<List<global::GameFrameX.Core.BaseInputOutput.BaseSelectPageResponse>> SelectAsync(global::GameFrameX.Core.BaseInputOutput.BaseSelectPageRequest input)
    {
        return base.SelectAsync(input);
    }
}

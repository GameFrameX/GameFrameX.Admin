using GameFrameX.Core.Api;
using Microsoft.AspNetCore.Mvc;

namespace DeclarationInspection.Fixtures;

/// <summary>仅在样例程序集内注册的三个接口映射对照。</summary>
/// <remarks>Exercises contract-only, target-only and custom routes in the fixture MVC graph.</remarks>
public sealed class ContractFixtureService : IAdminApiController, IImplicitAdd, IExplicitPage, ITargetList
{
    [HttpPost("custom")] public void Add() { }
    [HttpPost("customPage")] public void ReadPage() { }
    [HttpPost("list"), HttpPost("alias")] public void ReadList() { }
}

internal interface IImplicitAdd { void Add(); }
internal interface IExplicitPage { [HttpPost("page")] void ReadPage(); }
internal interface ITargetList { void ReadList(); }

/// <summary>同时声明公开与受保护的抽象槽。</summary>
/// <remarks>Declares public and protected abstract slots for the discovery comparison.</remarks>
public abstract class AbstractFixture : IAdminApiController
{
    [HttpPost("page")] public abstract void Page();
    [HttpPost("delete")] protected abstract void Delete();
}

/// <summary>提供抽象槽的实际派发目标。</summary>
/// <remarks>Supplies the concrete dispatch targets for the abstract slots.</remarks>
public sealed class ConcreteFixtureService : AbstractFixture
{
    public override void Page() { }
    protected override void Delete() { }
}

/// <summary>提供最初的自定义路由槽。</summary>
public abstract class CustomPageFixture : IAdminApiController
{
    [HttpPost("custom-root")] public virtual void Read() { }
}

/// <summary>在中间覆写首次声明标准分页模板。</summary>
public abstract class MiddlePageFixture : CustomPageFixture
{
    [HttpPost("page")] public override void Read() { }
}

/// <summary>直接使用中间覆写。</summary>
public sealed class InheritedPageFixtureService : MiddlePageFixture;

/// <summary>以独立的新槽隐藏中间覆写。</summary>
public sealed class HiddenPageFixtureService : MiddlePageFixture
{
    [HttpPost("hidden")] public new void Read() { }
}

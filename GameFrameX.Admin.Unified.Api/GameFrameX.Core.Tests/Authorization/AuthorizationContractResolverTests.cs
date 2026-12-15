using System.Reflection;
using GameFrameX.Core.Api;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Authorization.Contracts;
using GameFrameX.Core.Service.Base;
using GameFrameX.Core.Tests.Authorization.Evidence;
using GameFrameX.Core.Tests.Authorization.Fixtures;
using GameFrameX.Entity.Base;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GameFrameX.Core.Tests.Authorization;

/// <summary>
/// 按契约解析的纯函数测试：覆盖继承、覆写、屏蔽等价、类默认与方法例外、冲突与未知、夹具补足的变体，
/// 并以真实 MVC 动作全集验证解析结果与端点元数据逐键等价。
/// </summary>
public sealed class AuthorizationContractResolverTests
{
    private static readonly Type OrderService = typeof(GameFrameX.Application.CommerceCenter.GameOrder.GameOrderService);

    private static readonly Type FulfillmentService = typeof(GameFrameX.Application.CommerceCenter.GameOrderFulfillment.GameOrderFulfillmentService);

    private static readonly Type MailService = typeof(GameFrameX.Application.NoticeCenter.GameMail.GameMailService);

    private static readonly Type CampaignService = typeof(GameFrameX.Application.NoticeCenter.GameMailCampaign.GameMailCampaignService);

    private static readonly MethodInfo[] FirstBatchGetAsync =
    {
        OrderService.GetMethod("GetAsync")!, FulfillmentService.GetMethod("GetAsync")!, MailService.GetMethod("GetAsync")!, CampaignService.GetMethod("GetAsync")!,
    };


    /// <summary>A01：以实际 MVC 动作为全集，解析覆盖每个完整键，无阻断诊断，同方法多端点分行。</summary>
    [Fact]
    public void A01_RealCatalog_ResolvesEveryActualActionKeyWithoutConflicts()
    {
        var inputs = AdminActionDescriptorCatalog.All
            .Select(k => new AuthorizationActionInput(k.ConcreteType, k.Method, k.HttpMethod, k.RoutePath)).ToList();
        var resolution = AuthorizationContractResolver.ResolveCatalog(inputs);
        var expectedKeys = AdminActionDescriptorCatalog.All.Select(k => k.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        Assert.Empty(resolution.Conflicts);
        Assert.Equal(expectedKeys.Count, resolution.Descriptions.Count);
        Assert.Equal(expectedKeys.OrderBy(k => k, StringComparer.Ordinal), resolution.Descriptions.Select(d => d.Key).OrderBy(k => k, StringComparer.Ordinal));
        Assert.All(resolution.Descriptions, d =>
        {
            Assert.False(string.IsNullOrEmpty(d.ConcreteType));
            Assert.False(string.IsNullOrEmpty(d.ActionMethod));
            Assert.NotEmpty(d.Reasons);
        });
        // 同方法多端点分行：同一动作方法按不同谓词或模板各占一键，键不同不视为重复。
        var shared = typeof(OverloadService).GetMethod("Read", Type.EmptyTypes)!;
        var sharedResolution = AuthorizationContractResolver.ResolveCatalog(new[]
        {
            new AuthorizationActionInput(typeof(OverloadService), shared, "POST", "api/c418fixture/multi/read"),
            new AuthorizationActionInput(typeof(OverloadService), shared, "GET", "api/c418fixture/multi/read"),
        });
        Assert.Empty(sharedResolution.Conflicts);
        Assert.Equal(2, sharedResolution.Descriptions.Count);
        // 非动作不入集：object 成员与 NonAction 方法不会被解析成端点。
        Assert.DoesNotContain(resolution.Descriptions, d => d.ActionMethod is "ToString" or "Equals" or "GetHashCode");
    }

    /// <summary>A14：对全部真实端点，按契约解析的标记与端点元数据直接读到的标记逐键等价；分母来自独立枚举的真实描述符。</summary>
    [Fact]
    public void A14_Resolver_MatchesEndpointMetadataForEveryRealEndpoint()
    {
        var inputs = AdminActionDescriptorCatalog.All.Select(k => new AuthorizationActionInput(k.ConcreteType, k.Method, k.HttpMethod, k.RoutePath)).ToList();
        var metadata = AdminActionDescriptorCatalog.All.ToDictionary(
            k => k.Key,
            k => new AuthorizationEndpointFlags(
                k.Descriptor.EndpointMetadata.OfType<AllowAnonymousAttribute>().Any() || k.Method.GetCustomAttribute<AllowAnonymousAttribute>() != null,
                k.Descriptor.EndpointMetadata.OfType<AuthenticatedOnlyAttribute>().Any() || k.Method.GetCustomAttribute<AuthenticatedOnlyAttribute>() != null,
                k.Descriptor.EndpointMetadata.OfType<PlatformScopedAttribute>().Any() || k.Method.GetCustomAttribute<PlatformScopedAttribute>() != null,
                k.Descriptor.EndpointMetadata.OfType<MixedScopedAttribute>().Any() || k.Method.GetCustomAttribute<MixedScopedAttribute>() != null,
                k.Descriptor.EndpointMetadata.OfType<ApplicationReadActionAttribute>().Any() || k.Method.GetCustomAttribute<ApplicationReadActionAttribute>() != null),
            StringComparer.OrdinalIgnoreCase);

        var differences = AuthorizationCatalogComparison.Compare(metadata, AuthorizationContractResolver.ResolveCatalog(inputs).Descriptions);

        Assert.Empty(differences);
        Assert.Equal(AdminActionDescriptorCatalog.All.Count, inputs.Count);
        Assert.True(inputs.Count > 0, "真实动作全集不得为空。");
    }

    /// <summary>A14：分母由独立枚举得出——继承原方法、覆写与实现接口契约的动作，每个键的来源链可追溯到具体类型与方法。</summary>
    [Fact]
    public void A14_InheritedDenominator_EveryKeyHasTraceableSourceChain()
    {
        var inherited = AdminActionDescriptorCatalog.All.Where(k =>
            k.Method.DeclaringType != k.ConcreteType || AuthorizationContractResolver.VirtualChain(k.Method).Count > 1 || AdminActionDescriptorCatalog.InterfaceSources(k).Count > 0).ToList();
        Assert.True(inherited.Count > 0, "继承分母不得为空。");
        Assert.Equal(inherited.Count, inherited.Select(k => k.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        foreach (var key in inherited)
        {
            var description = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(key.ConcreteType, key.Method, key.HttpMethod, key.RoutePath));
            Assert.Equal(key.ConcreteType.FullName, description.ConcreteType);
            Assert.Equal(key.Method.Name, description.ActionMethod);
            Assert.Empty(description.Conflicts);
            var flags = AdminActionDescriptorCatalog.Flags(key);
            var declared = description.Sources.Where(s => s.Level == AuthorizationDeclarationLevel.Method).ToList();
            foreach (var level in AuthorizationContractResolver.VirtualChain(key.Method))
            {
                foreach (var marker in AuthorizationContractResolver.DeclaredMarkers(level))
                {
                    Assert.Contains(declared, s => s.Source == level.DeclaringType!.FullName + "::" + level.Name && s.Marker == marker);
                }
            }

            Assert.Equal(flags["is_read_action"], description.IsReadAction);
            Assert.Equal(flags["is_public"], description.IsPublic);
            Assert.Equal(flags["is_authenticated_only"], description.IsAuthenticatedOnly);
            Assert.Equal(flags["is_platform_scoped"], description.IsPlatformScoped);
            Assert.Equal(flags["is_mixed_scoped"], description.IsMixedScoped);
        }
    }

    /// <summary>A02a：屏蔽首批四处覆写上的重复读声明后，剩余契约独立给出同一描述；来源只少被屏蔽的那一层。</summary>
    [Fact]
    public void A02a_MaskingOverrideReadDeclaration_LeavesEquivalentDescription()
    {
        var routes = new Dictionary<Type, string>
        {
            [OrderService] = "api/gameorder/detail",
            [FulfillmentService] = "api/gameorderfulfillment/detail",
            [MailService] = "api/gamemail/detail",
            [CampaignService] = "api/gamemailcampaign/detail",
        };
        foreach (var method in FirstBatchGetAsync)
        {
            var type = method.DeclaringType!;
            var input = new AuthorizationActionInput(type, method, "GET", routes[type]);
            var full = AuthorizationContractResolver.Resolve(input);
            var masked = AuthorizationContractResolver.Resolve(input, candidate => candidate == method);

            Assert.True(full.IsReadAction);
            Assert.True(masked.IsReadAction);
            Assert.Equal(full.Identity, masked.Identity);
            Assert.Equal(full.Scope, masked.Scope);
            Assert.Equal(AuthorizationIdentity.Authenticated, full.Identity);
            Assert.Equal(AuthorizationScope.Application, full.Scope);
            // 迁移后的真实服务必须只从基类取得读约束；覆写恢复重复声明时用例应失败。
            var baseType = method.GetBaseDefinition().DeclaringType!;
            var overrideSource = type.FullName + "::GetAsync";
            var baseSource = baseType.FullName + "::GetAsync";
            Assert.False(method.IsDefined(typeof(ApplicationReadActionAttribute), inherit: false));
            Assert.Equal(new[] { baseSource }, full.Sources.Where(s => s.Marker == AuthorizationMarker.ApplicationReadAction).Select(s => s.Source));
            Assert.StartsWith("GameFrameX.Core.Service.Base.GenericCrudService`5[", baseSource);
            Assert.Equal(full.Sources, masked.Sources);
            var maskedReason = Assert.Single(masked.Reasons, r => r.StartsWith("read-action=true"));
            Assert.Contains(baseSource, maskedReason);
            Assert.DoesNotContain(overrideSource, maskedReason);
        }
    }

    [Theory]
    [InlineData("AddAsync")]
    [InlineData("UpdateAsync")]
    [InlineData("DeleteAsync")]
    public void StandardOwnedMutationReportsConcreteGuardSource(string action)
    {
        var type = typeof(GameFrameX.Application.NoticeCenter.GameRewardTemplate.GameRewardTemplateService);
        var method = type.GetMethod(action)!;
        var description = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(type, method, "POST", "api/sample/action"));
        Assert.Equal(AuthorizationScope.Application, description.Scope);
        Assert.Contains(description.Sources, source => source.Source.Contains("GameRewardTemplateEntity") && source.Source.Contains(action));
        Assert.False(description.IsReadAction);
        Assert.False(description.IsAuthenticatedOnly);
    }

    [Fact]
    public void VirtualSlotKeepsIntermediateReadConstraint()
    {
        var type = typeof(FinalReadService);
        var method = type.GetMethod(nameof(FinalReadService.Read))!;
        var description = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(type, method, "POST", "api/reference/read"));
        Assert.True(description.IsReadAction);
        Assert.Collection(AuthorizationContractResolver.VirtualChain(method),
            m => Assert.Equal(type, m.DeclaringType),
            m => Assert.Equal(typeof(IntermediateReadService), m.DeclaringType),
            m => Assert.Equal(typeof(RootReadService), m.DeclaringType));
    }

    private class RootReadService { public virtual void Read() { } }
    private class IntermediateReadService : RootReadService
    {
        [ApplicationReadAction] public override void Read() { }
    }
    private sealed class FinalReadService : IntermediateReadService { public override void Read() { } }

    /// <summary>A04：类默认不覆盖方法例外——本人操作保持仅登录，账号管理仍按平台；既有业务校验不变。</summary>
    [Fact]
    public void A04_ClassDefaultDoesNotOverrideMethodException()
    {
        var userService = typeof(GameFrameX.Core.Service.User.UserService);
        var self = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(userService, userService.GetMethod("GetBaseInfoAsync")!, "GET", "api/user/baseinfo"));
        var management = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(userService, userService.GetMethod("PageAsync")!, "POST", "api/user/page"));
        var jobService = typeof(GameFrameX.Application.Platform.Job.SystemJobService);
        var mixed = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(jobService, jobService.GetMethod("AddJobDetailAsync")!, "POST", "api/systemjob/addJobDetail"));
        var platformMethod = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(jobService, jobService.GetMethod("PersistAll")!, "POST", "api/systemjob/persistall"));

        Assert.Equal(AuthorizationIdentity.AuthenticatedOnly, self.Identity);
        Assert.Equal(AuthorizationScope.Platform, self.Scope);
        Assert.Contains(self.Reasons, r => r.Contains("方法例外"));
        Assert.Equal(AuthorizationIdentity.Authenticated, management.Identity);
        Assert.Equal(AuthorizationScope.Platform, management.Scope);
        Assert.Contains(management.Sources, s => s.Level == AuthorizationDeclarationLevel.Class && s.Source == userService.FullName);
        Assert.Equal(AuthorizationScope.Mixed, mixed.Scope);
        Assert.Contains(mixed.Reasons, r => r.Contains("优先于类默认"));
        Assert.Equal(AuthorizationScope.Platform, platformMethod.Scope);
    }

    /// <summary>A17：菱形接口的同一声明只计一次；两个不兼容接口在实现上产生阻断诊断并指出具体来源。</summary>
    [Fact]
    public void A17_DiamondInterfaceDeduplicates_AndIncompatibleInterfacesConflict()
    {
        // 菱形且带标记：同一接口声明经两条路径到达，来源只计一次；接口声明运行期不可见，仍产生阻断诊断。
        var diamond = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(typeof(DiamondService), typeof(DiamondService).GetMethod("Query")!, "POST", "api/c418fixture/diamond/query"));
        var diamondSources = diamond.Sources.Where(s => s.Level == AuthorizationDeclarationLevel.Interface).ToList();
        Assert.Equal(new[] { typeof(IReadContract).FullName + "::Query" }, diamondSources.Select(s => s.Source));
        var diamondConflict = Assert.Single(diamond.Conflicts);
        Assert.Equal(AuthorizationContractResolver.ConflictInterfaceDeclaration, diamondConflict.Code);
        // 菱形且无标记：可唯一解析，无阻断诊断。
        var plain = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(typeof(PlainDiamondService), typeof(PlainDiamondService).GetMethod("Query")!, "POST", "api/c418fixture/plaindiamond/query"));
        Assert.Empty(plain.Conflicts);
        Assert.Empty(plain.Sources);
        var incompatible = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(typeof(IncompatibleService), typeof(IncompatibleService).GetMethod("Query")!, "POST", "api/c418fixture/incompatible/query"));
        Assert.Single(incompatible.Conflicts, c => c.Code == AuthorizationContractResolver.ConflictInterfaceDeclaration);
        var conflict = Assert.Single(incompatible.Conflicts);
        Assert.Contains(conflict.Sources, s => s.Contains(nameof(IPlatformContract)) && s.Contains("Query"));
        Assert.Contains(conflict.Sources, s => s.Contains(nameof(IAuthenticatedContract)) && s.Contains("Query"));
    }

    /// <summary>A17：隐藏、重载与独立同名不并入继承链；开放泛型与非动作不生成描述。</summary>
    [Fact]
    public void A17_HiddenOverloadIndependentSameNameAndNonAction_AreSeparated()
    {
        // 隐藏（new）不并入虚方法链：基类的读声明不被隐藏方法继承。
        var hiddenMethod = typeof(HidingService).GetMethod("Read")!;
        Assert.Single(AuthorizationContractResolver.VirtualChain(hiddenMethod));
        var hidden = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(typeof(HidingService), hiddenMethod, "POST", "api/c418fixture/hiding/read"));
        Assert.False(hidden.IsReadAction);
        // 重载按签名各自解析：带参数的重载声明了读动作，无参重载没有，互不传染。
        var withKey = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(typeof(OverloadService), typeof(OverloadService).GetMethod("Read", new[] { typeof(string) })!, "POST", "api/c418fixture/overload/read"));
        var noArgument = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(typeof(OverloadService), typeof(OverloadService).GetMethod("Read", Type.EmptyTypes)!, "POST", "api/c418fixture/overload/read"));
        Assert.True(withKey.IsReadAction);
        Assert.False(noArgument.IsReadAction);
        var independent = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(typeof(IndependentSameNameService), typeof(IndependentSameNameService).GetMethod("GetAsync")!, "GET", "api/c418fixture/independent/detail"));
        Assert.Single(AuthorizationContractResolver.VirtualChain(typeof(IndependentSameNameService).GetMethod("GetAsync")!));
        Assert.False(independent.IsReadAction);
        Assert.Empty(AuthorizationContractResolver.ActionMethods(typeof(GenericCrudService<,,,,>)));
        Assert.Empty(AuthorizationContractResolver.ActionMethods(typeof(OpenGenericService<>)));
        // 非动作（NonAction）、静态成员与 object 成员都不是动作；继承的公共方法仍是动作。
        var actions = AuthorizationContractResolver.ActionMethods(typeof(HidingService));
        Assert.DoesNotContain(actions, m => m.Name == "Helper");
        Assert.DoesNotContain(actions, m => m.Name == "StaticHelper");
        Assert.DoesNotContain(actions, m => m.Name == "ToString");
        Assert.Contains(actions, m => m.Name == "Read" && m.DeclaringType == typeof(HidingBase));
    }

    /// <summary>A03：无契约、冲突契约、同键不同方法与标准读取含额外资源策略的夹具——正式校验阻断、诊断含键与来源。</summary>
    [Fact]
    public void A03_ConflictsAreReportedWithKeyAndSource()
    {
        var exclusive = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(typeof(ExclusiveService), typeof(ExclusiveService).GetMethod("Both")!, "POST", "api/c418fixture/exclusive/both"));
        Assert.Contains(exclusive.Conflicts, c => c.Code == AuthorizationContractResolver.ConflictExclusiveMarkers && c.Sources.Contains(typeof(ExclusiveService).FullName + "::Both"));

        var readWithMixed = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(typeof(ReadWithMixedService), typeof(ReadWithMixedService).GetMethod("Query")!, "POST", "api/c418fixture/readmixed/query"));
        Assert.Contains(readWithMixed.Conflicts, c => c.Code == AuthorizationContractResolver.ConflictReadActionWithMixedScope);

        var inputs = new[]
        {
            new AuthorizationActionInput(typeof(OverloadService), typeof(OverloadService).GetMethod("Read", Type.EmptyTypes)!, "POST", "api/c418fixture/dup/read"),
            new AuthorizationActionInput(typeof(OverloadService), typeof(OverloadService).GetMethod("Read", new[] { typeof(string) })!, "POST", "api/c418fixture/dup/read"),
            new AuthorizationActionInput(typeof(OverloadService), typeof(OverloadService).GetMethod("Read", Type.EmptyTypes)!, "GET", "api/c418fixture/dup/read"),
        };
        var resolution = AuthorizationContractResolver.ResolveCatalog(inputs);
        var duplicate = Assert.Single(resolution.Conflicts, c => c.Code == AuthorizationContractResolver.ConflictDuplicateKey);
        Assert.Equal("POST api/c418fixture/dup/read", duplicate.Message.Split('：')[0]);
        Assert.Equal(2, duplicate.Sources.Count);
        Assert.Equal(2, resolution.Descriptions.Count);

        var unknown = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(typeof(NoContractService), typeof(NoContractService).GetMethod("Do")!, "POST", "api/c418fixture/nocontract/do"));
        Assert.Empty(unknown.Conflicts);
        Assert.Equal(AuthorizationIdentity.Authenticated, unknown.Identity);
        Assert.NotEqual(AuthorizationScope.Application, unknown.Scope);
        Assert.False(unknown.IsAuthenticatedOnly);
        Assert.Empty(unknown.Sources);
    }

    /// <summary>A02b：新增标准读取样例——继承、覆写、方法改名与显式路由，无逐方法权限声明而推导等价。</summary>
    [Fact]
    public void A02b_NewStandardReadSample_NeedsNoPerMethodDeclaration()
    {
        var sample = typeof(RenamedSelectService);
        // 直接继承的 SelectStringAsync：来源只有基类声明。
        var inherited = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(sample, sample.GetMethod("SelectStringAsync")!, "POST", "api/c418renamed/selectstring"));
        Assert.True(inherited.IsReadAction);
        var baseSelectString = sample.GetMethod("SelectStringAsync")!.DeclaringType.FullName + "::SelectStringAsync";
        Assert.Equal(new[] { baseSelectString }, inherited.Sources.Select(s => s.Source));
        // 覆写并改用显式路由模板的 SelectAsync：覆写层没有任何逐方法声明，读动作只来自基类契约。
        var renamed = sample.GetMethod("SelectAsync")!;
        var overridden = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(sample, renamed, "POST", "api/c418renamed/lookup"));
        Assert.True(overridden.IsReadAction);
        Assert.Equal(AuthorizationScope.Application, overridden.Scope);
        Assert.Equal(AuthorizationIdentity.Authenticated, overridden.Identity);
        Assert.Empty(overridden.Sources.Where(s => s.Source == sample.FullName + "::SelectAsync"));
        Assert.Equal(2, AuthorizationContractResolver.VirtualChain(renamed).Count);
        Assert.Equal("api/c418renamed/lookup", overridden.RoutePath);
    }
}

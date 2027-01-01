using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>同一来源包的关闭、继承和自有配置互斥，停用或其他环境的自有支付配置也参与判定。</summary>
public sealed class PaymentPackageScopeTests
{
    [Theory]
    [InlineData("disabled", "分包已关闭支付")]
    [InlineData("other-channel", "继承与自有配置冲突")]
    [InlineData("foreign", "继承不成立")]
    [InlineData("multi-level", "继承不成立")]
    [InlineData("parent-off", "母包支付已关闭")]
    [InlineData("parent-deleted", "母包支付已关闭")]
    [InlineData("parent-disabled", "母包支付已关闭")]
    [InlineData("missing", "母包缺配置")]
    [InlineData("own-off", "支付配置已停用")]
    [InlineData("own-missing", "缺配置")]
    public void Resolver_DifferentiatesPackageFailureReasons(string scenario, string expected)
    {
        using (var fixture = new ClientApiTestDb())
        {
            fixture.InitBusinessTables(typeof(GamePaymentConfigEntity));
            var db = fixture.MainDb;
            var parent = fixture.SeedPackage(101, "master");
            var source = fixture.SeedPackage(104, "child");
            parent.PackageKind = PackageKindEnum.Master;
            source.PackageKind = PackageKindEnum.Derived;
            source.ParentPackageId = parent.Id;
            source.PlatformInheritanceMode = InheritanceModeEnum.Inherit;
            if (scenario == "foreign")
            {
                parent.ApplicationId = fixture.SeedApplication(220, "other-application").Id;
            }

            if (scenario == "multi-level")
            {
                parent.ParentPackageId = fixture.SeedPackage(102, "ancestor").Id;
            }

            if (scenario == "parent-off")
            {
                parent.PlatformInheritanceMode = InheritanceModeEnum.Disable;
            }

            if (scenario == "parent-deleted")
            {
                parent.IsDeleted = true;
            }

            if (scenario == "parent-disabled")
            {
                parent.IsEnabled = false;
            }

            if (scenario == "disabled")
            {
                source.PlatformInheritanceMode = InheritanceModeEnum.Disable;
            }

            if (scenario is "own-off" or "own-missing")
            {
                source.PlatformInheritanceMode = InheritanceModeEnum.Override;
            }

            db.Updateable(parent).ExecuteCommand();
            // 跨应用父链无法落库，直接把尚未持久化的候选对象交给解析器检查。
            if (scenario != "foreign")
            {
                db.Updateable(source).ExecuteCommand();
            }

            if (scenario is "other-channel" or "disabled" or "own-off")
            {
                db.Insertable(new GamePaymentConfigEntity
                {
                    Id = 401, ApplicationId = source.ApplicationId, PackageId = source.Id,
                    PayChannel = scenario == "other-channel" ? "apple" : "google",
                    IsSandbox = scenario == "other-channel", IsEnabled = scenario == "disabled",
                    IsDeleted = false, ConfigJson = "{}", Remark = ""
                }).ExecuteCommand();
            }

            var effective = GamePlayerOrderPaymentPackage.ResolveEffectivePackage(db, source, out var reason);
            if (scenario is "missing" or "own-missing" or "own-off")
            {
                Assert.Equal(scenario == "missing" ? parent.Id : source.Id, effective?.Id);
                Assert.Equal(expected, GamePlayerOrderPaymentPackage.MissingReason(db, source, "google", false));
            }
            else
            {
                Assert.Null(effective);
                Assert.Equal(expected, reason);
            }
        }
    }
}
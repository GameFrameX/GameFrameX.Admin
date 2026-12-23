using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GameFrameX.Core.Tests.Architecture;

public sealed class PaymentCompatibilityGuardTests
{
    private static CompilationUnitSyntax ReadSource(string path)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "GameFrameX.Admin.Unified.slnx")))
            { root = root.Parent; }
        Assert.NotNull(root);
        return SyntaxFactory.ParseCompilationUnit(File.ReadAllText(Path.Combine(root.FullName, path)));
    }

    [Theory]
    [InlineData("GameFrameX.Client.Api/Integrations/Payment/PaymentOptionSettingProvider.cs")]
    [InlineData("GameFrameX.Client.Api/GameUserPay/GameUserPayController.cs")]
    [InlineData("GameFrameX.Application/ClientDelivery/GamePaymentConfig/GamePaymentConfigService.cs")]
    [InlineData("GameFrameX.Entity/Business/Game/GamePaymentConfigEntity.cs")]
    public void PaymentScope_NoLegacyPackageOrRequestOverride(string path)
    {
        var source = ReadSource(path);
        Assert.NotEmpty(source.Members);
        foreach (var token in source.DescendantTokens())
        {
            Assert.DoesNotContain("PackageIdNormalized", token.ValueText, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("GameFrameX-Package-Id", token.ValueText, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotMatch("(?i)(enable|allow|use)(legacy|compat|defaultpayment|paymentfallback)", token.ValueText);
        }
        Assert.DoesNotContain(source.DescendantNodes().OfType<MemberAccessExpressionSyntax>(),
            access => access.Expression.GetLastToken().ValueText == "Request" &&
                      access.Name.Identifier.ValueText is "Query" or "Headers" or "Form");
    }

    [Fact]
    public void PurchaseRequest_LockAndLookupDoNotDependOnEnvironment()
    {
        var source = ReadSource("GameFrameX.Client.Api/GamePurchaseOrder/Services/PurchaseOrderService.cs");
        var key = source.DescendantNodes().OfType<VariableDeclaratorSyntax>().Single(v => v.Identifier.ValueText == "lockKey");
        var lookup = source.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "FindByRequestKeyAsync");
        foreach (var identifiers in new[] { key.DescendantTokens(), lookup.DescendantTokens() })
        {
            var names = identifiers.Select(token => token.ValueText).ToArray();
            Assert.Contains(nameof(GameFrameX.Entity.Business.Game.GamePurchaseOrderEntity.ApplicationId), names);
            Assert.Contains(nameof(GameFrameX.Entity.Business.Game.GamePurchaseOrderEntity.AccountId), names);
            Assert.Contains(nameof(GameFrameX.Entity.Business.Game.GamePurchaseOrderEntity.ClientRequestId), names);
            Assert.DoesNotContain("Environment", names);
            Assert.DoesNotContain("IsSandbox", names);
        }
    }
}

using GameFrameX.Client.Api.Services.PublicCallback;
using GameFrameX.Core.Tests.ClientApi;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Core.Tests.Architecture;

/// <summary>
/// R7 固定回调契约闭合集：Client.Api 运行时全部路由模板中含 <c>{appId</c> 段的集合，必须恰好等于声明的 C424 D7 固定回调集合
/// （<see cref="PublicCallbackEndpointAttribute" /> 且 CallbackKind 为 payment，形状为 应用段 + 分包段 + Notify 接口名），
/// 并与 ClientApiEndpointCoverageMatrix 的公开回调路由互相印证。新增任何带 {appId 段的非固定回调路由即失败，不再逐行放行。
/// </summary>
public sealed class LegacyScopeFixedCallbackRouteClosureTests
{
    private const string PaymentCallbackKind = "payment";
    private const string AliPay = "{appId:long:min(1)}/{packageId:long:min(1)}/NotifyAliPay";
    private const string WebShop = "{appId:long:min(1)}/{packageId:long:min(1)}/NotifyWebShop";

    [Fact]
    public async Task ClientApiRoutesContainingAppIdSegment_AreExactlyTheDeclaredFixedCallbacks()
    {
        using (var host = await ClientApiEndpointCoverageTests.StartClientHost())
        {
            var runtime = host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
                .Select(endpoint => (Route: endpoint.RoutePattern.RawText!.TrimStart('/'),
                    IsFixedCallback: endpoint.Metadata.GetMetadata<PublicCallbackEndpointAttribute>()?.CallbackKind == PaymentCallbackKind))
                .ToArray();
            var appIdRoutes = runtime.Where(item => LegacyScopeResidualRules.ContainsAppIdRouteSegment(item.Route)).Select(item => item.Route).ToArray();
            var declared = runtime.Where(item => item.IsFixedCallback).Select(item => item.Route).ToArray();

            var differences = LegacyScopeResidualRules.FixedCallbackRouteDifferences(appIdRoutes, declared);
            Assert.True(differences.Count == 0, "Client.Api 含 {appId 段的路由必须恰好等于 C424 D7 固定回调集合：\n" + string.Join("\n", differences));

            var matrixRoutes = ClientApiEndpointCoverageMatrix.ByKey.Values
                .Where(endpoint => endpoint.IsPublicCallback && (endpoint.Group == "payment-callback" || endpoint.Group == "web-shop-callback"))
                .Select(endpoint => endpoint.Route)
                .ToArray();
            Assert.Equal(matrixRoutes.Order(StringComparer.Ordinal), appIdRoutes.Order(StringComparer.Ordinal));
            Assert.NotEmpty(appIdRoutes);
        }
    }

    [Fact]
    public void InjectedAppIdRouteOutsideFixedCallbacks_Fails()
    {
        var declared = new[] { AliPay, WebShop };
        Assert.Empty(LegacyScopeResidualRules.FixedCallbackRouteDifferences(declared, declared));

        var injected = declared.Append("{appId:long:min(1)}/{packageId:long:min(1)}/NotifyProbe").ToArray();
        var difference = Assert.Single(LegacyScopeResidualRules.FixedCallbackRouteDifferences(injected, declared));
        Assert.Contains("{appId:long:min(1)}/{packageId:long:min(1)}/NotifyProbe", difference, StringComparison.Ordinal);

        var nonCallback = declared.Append("api/GameAnnouncementService/List/{appId:long}").ToArray();
        Assert.Equal(2, LegacyScopeResidualRules.FixedCallbackRouteDifferences(nonCallback, declared).Count);
    }

    [Fact]
    public void DeclaredCallbackMissingAppIdSegment_Fails()
    {
        var differences = LegacyScopeResidualRules.FixedCallbackRouteDifferences(new[] { AliPay }, new[] { AliPay, "api/GamePlayerOrder/NotifyWebShop" });
        var difference = Assert.Single(differences);
        Assert.Contains("api/GamePlayerOrder/NotifyWebShop", difference, StringComparison.Ordinal);
    }

    [Fact]
    public void MalformedShape_Fails()
    {
        var differences = LegacyScopeResidualRules.FixedCallbackRouteDifferences(new[] { "api/{appId:long}/NotifyProbe" }, new[] { "api/{appId:long}/NotifyProbe" });
        var difference = Assert.Single(differences);
        Assert.Contains("形状不符", difference, StringComparison.Ordinal);
    }
}

using System.Linq;
using System.Text.RegularExpressions;

namespace GameFrameX.Core.Tests.Architecture;

// 发货账本收敛守护：订单履约只剩 game_player_order_fulfillment_entity 一本账，由 GamePlayerOrderFulfillmentDispatcher 唯一推进。
// 1) 旧实现（v1 签名协议、独立采购账本、运营操作记录表、分页快照表、GamePlayerOrderShipService、网页商城自发貨分支）的字面量不得回潮；
// 2) 账本行写入只允许出现在 Application/CommerceCenter/GamePlayerOrder/Fulfillment/；
// 3) 角色累充（AllRecharge）与订单 Shipped 状态写入只允许 GamePlayerOrderFulfillmentDispatcher；
// 4) 订单域直调游戏服发货路由（post_mail / req_player_send_item 家族）只允许 FulfillmentClient，禁止第二个投递入口。
// 扫描对象为生产源码（剔除注释），测试程序集、构建产物与第三方支付镜像目录不参与。
public sealed class FulfillmentLedgerGuardTests
{
    private static readonly string RepositoryRoot = GetRepositoryRoot();

    private static readonly string FulfillmentDirectory =
        Path.Combine(RepositoryRoot, "GameFrameX.Application", "CommerceCenter", "GamePlayerOrder", "Fulfillment") + Path.DirectorySeparatorChar;

    private static readonly string DispatcherPath = Path.Combine(FulfillmentDirectory, "GamePlayerOrderFulfillmentDispatcher.cs");
    private static readonly string FulfillmentClientPath = Path.Combine(FulfillmentDirectory, "FulfillmentClient.cs");

    // 订单域目录：应用层订单、账本、商城与商城失败单；客户端订单、商城与支付回调。邮件域与兑换码域不在此列，它们不是订单履约。
    private static readonly string[] OrderDomainPrefixes =
    {
        "GameFrameX.Application/CommerceCenter/GamePlayerOrder/", "GameFrameX.Application/CommerceCenter/GamePlayerOrderFulfillment/",
        "GameFrameX.Application/CommerceCenter/GameWebShop/", "GameFrameX.Application/CommerceCenter/GameWebShopOrder/",
        "GameFrameX.Client.Api/GamePlayerOrder/", "GameFrameX.Client.Api/GameWebShop/", "GameFrameX.Client.Api/Integrations/Payment/"
    };

    private static readonly string[] GameServerDeliveryRoutes = { "post_mail", "req_player_send_item", "query_player_send_item", "req_player_refund_order" };

    // 运营中心通用 CRUD 写入器按实体反射落库（不针对账本写状态），作为唯一例外登记。
    private static readonly string GenericOperationsWriterPath = Path.Combine(
        RepositoryRoot, "GameFrameX.Application", "GmCenter", "OperationsApplicationReferences.cs");

    private static readonly Regex CommentRegex = new(@"/\*[\s\S]*?\*/|(?<!:)//.*", RegexOptions.Compiled);

    private static readonly string[] RemovedTypesAndProtocols =
    {
        "DispatchProtocol", "PurchaseOrderDeliveryState", "purchase_order_fulfill", "purchase-order-v1",
        "GamePurchaseOrderFulfillmentEntity", "GamePurchaseOperatorRequestEntity", "GamePurchaseOrderPageSnapshotEntity",
        "GamePlayerOrderShipService", "FulfillmentLedgerIdempotencyStore", "GamePlayerOrderTransactionResult",
        "WebShopPayChannel", "NotifyOrderLocks", "InsertFailedWebShopOrderAsync", "PreparedWebShopOrderRedo"
    };

    private static readonly Regex LedgerWriteRegex = new(@"\.(Insertable|Updateable)(?:<[^>]*GamePlayerOrderFulfillmentEntity[^>]*>)?\s*\(", RegexOptions.Compiled);
    private static readonly Regex RechargeWriteRegex = new(@"\b\w+\.AllRecharge\s*==", RegexOptions.Compiled);
    private static readonly Regex ShippedCompareRegex = new(@"\bStatus\s*==\s*GamePlayerOrderStatusEnum\.Shipped\b", RegexOptions.Compiled);
    private static readonly Regex SetColumnsRegex = new(@"\.SetColumns\s*\(", RegexOptions.Compiled);

    [Fact]
    public void ProductionSources_ContainNoRemovedFulfillmentTypesOrProtocols()
    {
        var offenders = new List<string>();
        foreach (var source in EnumerateProductionSources())
        {
            foreach (var token in RemovedTypesAndProtocols)
            {
                if (source.Code.Contains(token, StringComparison.Ordinal))
                {
                    offenders.Add(Relative(source.Path) + " -> " + token);
                }
            }
        }

        Assert.True(offenders.Count == 0, "生产代码出现已删除的旧发货实现字面量（统一账本收敛后不得回潮）：" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void LedgerRows_AreWrittenOnlyByFulfillmentDirectory()
    {
        var offenders = new List<string>();
        foreach (var source in EnumerateProductionSources())
        {
            var writes = LedgerWriteRegex.Matches(source.Code);
            if (writes.Count == 0 || !source.Code.Contains("GamePlayerOrderFulfillmentEntity", StringComparison.Ordinal))
            {
                continue;
            }

            if (source.Path.StartsWith(FulfillmentDirectory, StringComparison.Ordinal) || source.Path == GenericOperationsWriterPath)
            {
                continue;
            }

            // GamePlayerOrderFulfillmentService 只读账本；其余任何文件对账本行 Insertable/Updateable 均判失败
            offenders.Add(Relative(source.Path) + " -> " + writes.Count + " 处 Insertable/Updateable");
        }

        Assert.True(offenders.Count == 0,
            "game_player_order_fulfillment_entity 的写入只允许出现在 GameFrameX.Application/CommerceCenter/GamePlayerOrder/Fulfillment/：" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void RoleRecharge_IsWrittenOnlyByFulfillmentDispatcher()
    {
        var offenders = EnumerateProductionSources()
            .Where(source => source.Path != DispatcherPath)
            .SelectMany(source => RechargeWriteRegex.Matches(source.Code).Select(_ => Relative(source.Path)))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.True(offenders.Count == 0,
            "GamePlayerEntity.AllRecharge 写入只允许 GamePlayerOrderFulfillmentDispatcher（账本结算）：" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void OrderShippedStatus_IsWrittenOnlyByFulfillmentDispatcher()
    {
        var offenders = EnumerateProductionSources()
            .Where(source => source.Path != DispatcherPath && SetColumnsAssignsShipped(source.Code))
            .Select(source => Relative(source.Path))
            .ToList();

        Assert.True(offenders.Count == 0,
            "GamePlayerOrderStatusEnum.Shipped 的赋值写入只允许 GamePlayerOrderFulfillmentDispatcher：" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    /// <summary>
    /// 第二个投递入口检测：订单域内以字面量直调游戏服发货路由（商城回调 / 商城失败单重做经 post_mail 直发）即判失败，
    /// 发货只能经 FulfillmentClient。邮件域（GameMailService / GameMailDeliveryJob）与兑换码域（GameRedeemCode）不在订单域内。
    /// </summary>
    [Fact]
    public void OrderDomain_CallsGameServerDeliveryRoutesOnlyThroughFulfillmentClient()
    {
        var offenders = new List<string>();
        var clientPath = Relative(FulfillmentClientPath);
        foreach (var source in EnumerateProductionSources())
        {
            var path = Relative(source.Path);
            if (path == clientPath || !OrderDomainPrefixes.Any(prefix => path.StartsWith(prefix, StringComparison.Ordinal)))
            {
                continue;
            }

            foreach (var route in GameServerDeliveryRoutes)
            {
                if (source.Code.Contains("\"" + route + "\"", StringComparison.Ordinal))
                {
                    offenders.Add(path + " -> " + route);
                }
            }
        }

        Assert.True(offenders.Count == 0,
            "订单域直调游戏服发货路由只允许 FulfillmentClient（禁止第二个投递入口）：" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    /// <summary>SetColumns 调用体内出现 Status == GamePlayerOrderStatusEnum.Shipped 即视为赋值写入（按括号配对截取整个调用）。</summary>
    private static bool SetColumnsAssignsShipped(string code)
    {
        foreach (Match match in SetColumnsRegex.Matches(code))
        {
            var depth = 0;
            var index = match.Index + match.Length - 1;
            for (; index < code.Length; index++)
            {
                if (code[index] == '(')
                {
                    depth++;
                }
                else if (code[index] == ')' && --depth == 0)
                {
                    break;
                }
            }

            var body = code.Substring(match.Index, Math.Min(code.Length, index + 1) - match.Index);
            if (ShippedCompareRegex.IsMatch(body))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<SourceFile> EnumerateProductionSources()
    {
        var excluded = new[] { "GameFrameX.Core.Tests", "bin", "obj", "Payment" };
        return Directory.EnumerateFiles(RepositoryRoot, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part => excluded.Contains(part, StringComparer.Ordinal)))
            .Select(path => new SourceFile(path, CommentRegex.Replace(File.ReadAllText(path), string.Empty)));
    }

    private static string Relative(string path)
    {
        return Path.GetRelativePath(RepositoryRoot, path).Replace(Path.DirectorySeparatorChar, '/');
    }

    private static string GetRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "GameFrameX.Admin.Unified.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found from " + AppContext.BaseDirectory);
    }

    private sealed record SourceFile(string Path, string Code);
}
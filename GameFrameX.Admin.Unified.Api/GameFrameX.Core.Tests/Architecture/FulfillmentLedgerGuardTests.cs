using System.Linq;
using System.Text.RegularExpressions;

namespace GameFrameX.Core.Tests.Architecture;

// 发货账本收敛守护：订单履约只剩 game_order_fulfillment_entity 一本账，由 FulfillmentDispatcher 唯一推进。
// 1) 旧实现（v1 签名协议、独立采购账本、运营操作记录表、分页快照表、GameOrderShipService）的字面量不得回潮；
// 2) 账本行写入只允许出现在 Application/CommerceCenter/GameOrder/Fulfillment/；
// 3) 角色累充（AllRecharge）与订单 Shipped 状态写入只允许 FulfillmentDispatcher 与保留直连发货的 GameWebShopController。
// 扫描对象为生产源码（剔除注释），测试程序集、构建产物与第三方支付镜像目录不参与。
public sealed class FulfillmentLedgerGuardTests
{
    private static readonly string RepositoryRoot = GetRepositoryRoot();
    private static readonly string FulfillmentDirectory =
        Path.Combine(RepositoryRoot, "GameFrameX.Application", "CommerceCenter", "GameOrder", "Fulfillment") + Path.DirectorySeparatorChar;
    private static readonly string DispatcherPath = Path.Combine(FulfillmentDirectory, "FulfillmentDispatcher.cs");
    private static readonly string WebShopControllerPath = Path.Combine(
        RepositoryRoot, "GameFrameX.Client.Api", "GameWebShop", "GameWebShopController.cs");

    // 运营中心通用 CRUD 写入器按实体反射落库（不针对账本写状态），作为唯一例外登记。
    private static readonly string GenericOperationsWriterPath = Path.Combine(
        RepositoryRoot, "GameFrameX.Application", "GmCenter", "OperationsApplicationReferences.cs");

    private static readonly Regex CommentRegex = new(@"/\*[\s\S]*?\*/|(?<!:)//.*", RegexOptions.Compiled);

    private static readonly string[] RemovedTypesAndProtocols =
    {
        "DispatchProtocol", "PurchaseOrderDeliveryState", "purchase_order_fulfill", "purchase-order-v1",
        "GamePurchaseOrderFulfillmentEntity", "GamePurchaseOperatorRequestEntity", "GamePurchaseOrderPageSnapshotEntity",
        "GameOrderShipService", "FulfillmentLedgerIdempotencyStore", "PurchaseOrderTransactionResult",
    };

    private static readonly Regex LedgerWriteRegex = new(@"\.(Insertable|Updateable)(?:<[^>]*GameOrderFulfillmentEntity[^>]*>)?\s*\(", RegexOptions.Compiled);
    private static readonly Regex RechargeWriteRegex = new(@"\b\w+\.AllRecharge\s*==", RegexOptions.Compiled);
    private static readonly Regex ShippedCompareRegex = new(@"\bStatus\s*==\s*OrderStatusEnum\.Shipped\b", RegexOptions.Compiled);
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
            if (writes.Count == 0 || !source.Code.Contains("GameOrderFulfillmentEntity", StringComparison.Ordinal))
            {
                continue;
            }

            if (source.Path.StartsWith(FulfillmentDirectory, StringComparison.Ordinal) || source.Path == GenericOperationsWriterPath)
            {
                continue;
            }

            // GameOrderFulfillmentService 只读账本；其余任何文件对账本行 Insertable/Updateable 均判失败
            offenders.Add(Relative(source.Path) + " -> " + writes.Count + " 处 Insertable/Updateable");
        }

        Assert.True(offenders.Count == 0,
            "game_order_fulfillment_entity 的写入只允许出现在 GameFrameX.Application/CommerceCenter/GameOrder/Fulfillment/：" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void RoleRecharge_IsWrittenOnlyByFulfillmentDispatcherAndWebShopCallback()
    {
        var allowed = new HashSet<string>(StringComparer.Ordinal) { DispatcherPath, WebShopControllerPath };
        var offenders = EnumerateProductionSources()
            .Where(source => !allowed.Contains(source.Path))
            .SelectMany(source => RechargeWriteRegex.Matches(source.Code).Select(_ => Relative(source.Path)))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.True(offenders.Count == 0,
            "GameRoleEntity.AllRecharge 写入只允许 FulfillmentDispatcher（账本结算）与 GameWebShopController（商城直连回调）：" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void OrderShippedStatus_IsWrittenOnlyByFulfillmentDispatcherAndWebShopCallback()
    {
        var allowed = new HashSet<string>(StringComparer.Ordinal) { DispatcherPath, WebShopControllerPath };
        var offenders = EnumerateProductionSources()
            .Where(source => !allowed.Contains(source.Path) && SetColumnsAssignsShipped(source.Code))
            .Select(source => Relative(source.Path))
            .ToList();

        Assert.True(offenders.Count == 0,
            "OrderStatusEnum.Shipped 的赋值写入只允许 FulfillmentDispatcher 与 GameWebShopController：" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    /// <summary>SetColumns 调用体内出现 Status == OrderStatusEnum.Shipped 即视为赋值写入（按括号配对截取整个调用）。</summary>
    private static bool SetColumnsAssignsShipped(string code)
    {
        foreach (Match match in SetColumnsRegex.Matches(code))
        {
            var depth = 0;
            var index = match.Index + match.Length - 1;
            for (; index < code.Length; index++)
            {
                if (code[index] == '(') { depth++; }
                else if (code[index] == ')' && --depth == 0) { break; }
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

    private static string Relative(string path) => Path.GetRelativePath(RepositoryRoot, path).Replace(Path.DirectorySeparatorChar, '/');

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

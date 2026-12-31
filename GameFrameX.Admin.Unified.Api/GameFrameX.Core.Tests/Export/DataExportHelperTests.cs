using GameFrameX.Application.ClientDelivery.AdvertisementReward.Dto;
using GameFrameX.Application.ClientDelivery.ChannelDefinition.Dto;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Application.CommerceCenter.GamePlayerOrderFulfillment.Dto;
using GameFrameX.Core.Export;
using Microsoft.AspNetCore.Mvc;
using MiniExcelLibs;

namespace GameFrameX.Core.Tests.Export;

/// <summary>
/// DataExportHelper 列白名单投影与敏感字段过滤测试。
/// 断言：仅输出存在对应属性的白名单列；标记 ExportSensitive 的字段即便被请求也强制剔除；
/// 列顺序遵循前端白名单顺序（去掉被剔除项后的相对顺序）。
/// </summary>
public class DataExportHelperTests
{
    [Fact]
    public async Task BuildExcel_FiltersSensitiveAndUnknown_AndPreservesWhitelistOrder()
    {
        var rows = new List<SampleRow>
        {
            new() { Id = 1, Name = "Alice", Secret = "shh", },
            new() { Id = 2, Name = "Bob", Secret = "shh2", },
        };
        var columns = new List<ExportColumnRequest>
        {
            new() { Field = "Name", Header = "名称", },
            new() { Field = "Secret", Header = "密钥", },
            new() { Field = "NonExistent", Header = "幽灵", },
            new() { Field = "Id", Header = "编号", },
        };

        var result = await DataExportHelper.BuildExcelResultAsync(rows, columns, "测试");
        var fileStreamResult = Assert.IsType<FileStreamResult>(result);
        Assert.EndsWith("测试.xlsx", fileStreamResult.FileDownloadName);

        fileStreamResult.FileStream.Position = 0;
        var rowsBack = MiniExcel.Query(fileStreamResult.FileStream, true)
                                .Cast<IDictionary<string, object>>()
                                .ToList();

        Assert.Equal(2, rowsBack.Count);
        Assert.Equal("名称,编号", string.Join(",", rowsBack[0].Keys));
        Assert.Equal("Alice", rowsBack[0]["名称"]?.ToString());
        Assert.Equal("1", rowsBack[0]["编号"]?.ToString());
        Assert.False(rowsBack[0].ContainsKey("密钥"), "敏感字段必须被剔除，不能进入导出文件");
        Assert.False(rowsBack[0].ContainsKey("幽灵"), "不存在属性的白名单项必须被剔除");
    }

    [Fact]
    public async Task BuildExcel_EmptyColumns_ProducesHeaderOnlySheet()
    {
        var rows = new List<SampleRow> { new() { Id = 1, Name = "A", Secret = "s", }, };

        var result = await DataExportHelper.BuildExcelResultAsync(rows, new List<ExportColumnRequest>(), "空");

        var fileStreamResult = Assert.IsType<FileStreamResult>(result);
        Assert.EndsWith("空.xlsx", fileStreamResult.FileDownloadName);
    }

    [Fact]
    public async Task AutomaticExport_RejectsForbiddenAndForgedFields_AndKeepsRequestHeadersLocal()
    {
        var row = new AutomaticRow();
        var first = await ReadHeaders(row, "unknown", "privateValue", "ignored", "payload", "history",
            "hidden", "secret", "item", "amount", "name");
        Assert.Equal(new[] { "amount", "name" }, first);
        Assert.Equal(new[] { "NAME", "Amount" }, await ReadHeaders(row, "NAME", "Amount"));
    }

    [Fact]
    public async Task ExplicitExport_DenialsOverridePermission_AndNewPropertiesArePrivate()
    {
        var headers = await ReadHeaders(new RestrictedRow(), "secret", "approved", "ignored", "hidden", "unapproved", "payload");
        Assert.Equal("approved", Assert.Single(headers));
    }

    [Fact]
    public async Task BusinessResponses_KeepTheirExportContracts()
    {
        await AssertContract(new GamePlayerOrderDetailResponse(),
            "Id Status Amount AreaId PlayerId AccountId Content PayChannel ProductId Channel IsSandbox AdventureSuffix OrderId SubChannel PlayerRegisterTime CreatedTime");
        await AssertContract(new GamePlayerOrderFulfillmentDetailResponse(),
            "OrderId Type Status PayChannel ProviderTransactionId ProductId Amount PlayerId AreaId AccountId IdempotencyKey OperatorId CreatedTime");
        await AssertContract(new GameAdvertisementRewardResponse(),
            "Provider TransactionId AdvertisementUnit Status RewardItem RewardAmount RoleId UserId AreaId IdempotencyKey FailureReason CreatedTime");
        await AssertContract(new ChannelDefinitionResponse(),
            "Id Code Name Scope PlatformCode ChannelType IsSystemLocked Description IsDefault IsEnabled CreatedTime CreatedName UpdateTime UpdatedName RowVersion");
    }

    private static async Task AssertContract<T>(T row, string expected)
    {
        var requested = typeof(T).GetProperties().Select(property => property.Name).ToArray();
        Assert.Equal(expected.Split(' ').Order(), (await ReadHeaders(row, requested)).Order());
    }

    private static async Task<string[]> ReadHeaders<T>(T row, params string[] fields)
    {
        var columns = fields.Select(field => new ExportColumnRequest { Field = field, Header = field }).ToList();
        var payload = await DataExportHelper.BuildExcelPayloadAsync(new[] { row }, columns, "导出契约");
        using (var stream = new MemoryStream(payload.Bytes))
        {
            return Assert.Single(MiniExcel.Query(stream, true).Cast<IDictionary<string, object>>()).Keys.ToArray();
        }
    }

    private class AutomaticRow
    {
        public decimal? Amount => 3;
        public string Name => "name";
        public string PrivateValue { private get; set; } = "private";
        public string this[int index] => throw new InvalidOperationException();
        public List<string> History => throw new InvalidOperationException();
        [Exportable] public object Payload => throw new InvalidOperationException();
        [Exportable, ExportIgnore] public string Ignored => throw new InvalidOperationException();
        [Exportable, global::System.Text.Json.Serialization.JsonIgnore] public string Hidden => throw new InvalidOperationException();
        [Exportable, ExportSensitive] public virtual string Secret => throw new InvalidOperationException();
    }

    [ExplicitExport]
    private sealed class RestrictedRow : AutomaticRow
    {
        [Exportable] public string Approved => "visible";
        public string Unapproved => throw new InvalidOperationException();
        public override string Secret => throw new InvalidOperationException();
    }

    public class SampleRow
    {
        public long Id { get; set; }

        public string Name { get; set; } = null!;

        [ExportSensitive] public string Secret { get; set; } = null!;
    }
}
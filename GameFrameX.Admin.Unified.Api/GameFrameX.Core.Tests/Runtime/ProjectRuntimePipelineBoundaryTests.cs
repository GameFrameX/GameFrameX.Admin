using System.Text.Json;
using GameFrameX.Foundation.Json;
using GameFrameX.Core.Serialization;

namespace GameFrameX.Core.Tests.Runtime;

public sealed class ProjectRuntimePipelineBoundaryTests
{
    [Fact]
    public void JsonHelper_KeepsAdminJsonContract()
    {
        var json = JsonHelper.Serialize(new RuntimeJsonSample
        {
            UserId = 123,
            CreatedTime = new DateTime(2026, 7, 27, 8, 9, 10, DateTimeKind.Local),
        }, JsonSerializerOptionsProvider.Admin);

        Assert.Contains("\"UserId\":\"123\"", json);
        Assert.Contains("\"CreatedTime\":\"2026-07-27 08:09:10\"", json);

        var roundTripped = JsonHelper.Deserialize<RuntimeJsonSample>("{\"userId\":\"456\",\"createdTime\":\"2026-07-27 08:09:10\"}", JsonSerializerOptionsProvider.Admin);
        Assert.NotNull(roundTripped);
        Assert.Equal(456, roundTripped!.UserId);
    }

    [Fact]
    public void JsonHelper_AdminAndHostWriteTheSameIdentifiersAndDates()
    {
        var hostOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        JsonSerializerOptionsProvider.Configure(hostOptions);
        const long identifier = 9007199254740993;
        var value = new
        {
            UserId = identifier,
            RowVersion = identifier,
            Identifiers = new List<long> { identifier },
            CreatedTime = 1784073600L,
            StartTime = new DateTime(2026, 7, 27, 8, 9, 10, DateTimeKind.Local),
        };

        var json = JsonHelper.Serialize(value, JsonSerializerOptionsProvider.Admin);
        Assert.Equal(JsonSerializer.Serialize(value, hostOptions), json);
        var root = JsonElement.Parse(json);
        Assert.Equal("9007199254740993", root.GetProperty("UserId").GetString());
        Assert.Equal("9007199254740993", root.GetProperty("RowVersion").GetString());
        Assert.Equal("9007199254740993", root.GetProperty("Identifiers")[0].GetString());
        Assert.Equal(1784073600L, root.GetProperty("CreatedTime").GetInt64());
        Assert.Equal("2026-07-27 08:09:10", root.GetProperty("StartTime").GetString());
    }

    [Fact]
    public void JsonHelper_LoginCredentialRejectsUnknownAndDuplicateProperties()
    {
        var options = JsonSerializerOptionsProvider.LoginCredential;
        Assert.Throws<JsonException>(() => JsonHelper.Deserialize<RuntimeJsonSample>("{\"Unknown\":1}", options));
        Assert.Throws<JsonException>(() => JsonHelper.Deserialize<RuntimeJsonSample>("{\"UserId\":1,\"UserId\":2}", options));
    }

    [Fact]
    public void StartupAndLogging_UseProjectRuntimeSetupEntrypoints()
    {
        var root = FindRepoRoot();
        var webStartup = File.ReadAllText(Path.Combine(root, "GameFrameX.Web.Api/Startup.cs"));
        var loggingSetup = File.ReadAllText(Path.Combine(root, "GameFrameX.Core/Logging/LoggingSetup.cs"));

        // ：Application.Platform/Startup.cs 已删除，调度注册收敛到 Web.Core/Startup.cs 一处。
        // Admin 与 Game 两套调度入口都在 Web.Core 启动管线注册，且均使用项目封装而非历史框架遗留 .AddSchedule(。
        Assert.Contains("AddAdminSchedule", webStartup);
        Assert.Contains("AddGameSchedule", webStartup);
        Assert.DoesNotContain(".AddSchedule(", webStartup);
        Assert.Contains("AddProjectDatabaseOperationLogging", loggingSetup);
        Assert.Contains("AddProjectElasticSearchLogging", loggingSetup);
        Assert.DoesNotContain("AddDatabaseLogging<", loggingSetup);
    }

    private static string FindRepoRoot()
    {
        var current = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (current != null)
        {
            if (File.Exists(Path.Combine(current.FullName, "GameFrameX.Admin.Unified.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Cannot find GameFrameX.Admin.Unified.slnx from test working directory.");
    }

    private sealed class RuntimeJsonSample
    {
        public long UserId { get; set; }

        public DateTime CreatedTime { get; set; }
    }
}

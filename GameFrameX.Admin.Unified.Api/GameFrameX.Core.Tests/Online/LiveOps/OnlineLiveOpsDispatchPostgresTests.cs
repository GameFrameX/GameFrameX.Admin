using GameFrameX.Core.Tests.HttpTesting;
using System.Net.Http.Json;
using System.Text.Json;
using GameFrameX.Entity.Game.Mail;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace GameFrameX.Core.Tests.Online.LiveOps;

/// <summary>普通成员持真实登录令牌，经正式 Web 和 Online HTTP 客户端验证五种派发来源。</summary>
public sealed class OnlineLiveOpsDispatchPostgresTests
    : IClassFixture<DispatchPostgresWebHost>
{
    private readonly DispatchPostgresWebHost host;
    private readonly ITestOutputHelper output;

    public OnlineLiveOpsDispatchPostgresTests(DispatchPostgresWebHost host, ITestOutputHelper output)
    {
        this.host = host;
        this.output = output;
    }

    private const string Reason = "合成运营记录同步";

    [SkippableFact]
    public async Task RemoteConfigAdd_ValidatesMissingStorageFieldBeforeInsert()
    {
        host.RequirePostgres();
        var fields = new Dictionary<string, object>
        {
            ["channel"] = "test", ["platform"] = "Android", ["package"] = "default", ["language"] = "zh",
            ["appVersion"] = "1.0", ["content"] = "{}", ["checkResourceUrl"] = "http://127.0.0.1/check",
            ["checkAppVersionUrl"] = "http://127.0.0.1/version", ["description"] = ""
        };
        using (var incomplete = await host.AddConfigAsync(fields))
        {
            fields.Add("aotCodeList", "[]");
            using (var complete = await host.AddConfigAsync(fields))
            {
                var invalid = await incomplete.Content.ReadFromJsonAsync<JsonElement>();
                var valid = await complete.Content.ReadFromJsonAsync<JsonElement>();
                output.WriteLine("PREPARATION " + JsonSerializer.Serialize(new
                {
                    omitted = "AotCodeList",
                    incomplete = (int)incomplete.StatusCode, incompleteCode = invalid.GetProperty("code").GetInt32(),
                    complete = (int)complete.StatusCode, completeCode = valid.GetProperty("code").GetInt32()
                }));
                Assert.Equal(200, (int)complete.StatusCode);
                Assert.Equal(0, valid.GetProperty("code").GetInt32());
                Assert.Equal(400, (int)incomplete.StatusCode);
                Assert.Equal(20000002, invalid.GetProperty("code").GetInt32());
            }
        }
    }

    [SkippableTheory]
    [InlineData(1, "publishRemoteConfig", "ConfigId")]
    [InlineData(2, "syncDeviceGroup", "DeviceGroupId")]
    [InlineData(3, "syncScheduledTask", "JobId")]
    [InlineData(4, "pushAnnouncement", "AnnouncementId")]
    [InlineData(5, "publish_mail_campaign", "")]
    public async Task Dispatch_EnforcesGrantAndOwnership_AndPreservesSourceReceipt(int source, string action, string field)
    {
        host.RequirePostgres();
        long key = 8100500 + source, server = 7200100 + source;
        var receiver = WebApplication.CreateBuilder();
        receiver.Logging.ClearProviders();
        receiver.WebHost.UseUrls("http://127.0.0.1:0");
        var receipts = new List<object>();
        var firstPublications = 0;
        var effective = 0;
        var refuse = false;
        var version = "confirmed-" + source;
        await using (var app = IsolatedControllerHost<RemoteDispatchTestController>.Build<RequestDelegate>(receiver, async (HttpContext context) =>
                     {
                         var body = await context.Request.ReadFromJsonAsync<JsonElement>();
                         if (context.Request.Path == "/game/api/publish_mail_campaign" && source == 5)
                         {
                             firstPublications++;
                             var publication = new { Code = 0, CampaignId = 77, Version = 7, PublishedTime = 1797000000 };
                             receipts.Add(new { path = context.Request.Path.Value, body, ack = publication });
                             await context.Response.WriteAsJsonAsync(new { code = 0, data = JsonSerializer.Serialize(publication) });
                             return;
                         }

                         var valid = context.Request.Path == "/online/admin/" + action && body.TryGetProperty(field, out var id)
                                                                                       && id.GetInt64() == key && body.GetProperty("ServerId").GetInt64() == server
                                                                                       && body.GetProperty("Reason").GetString() == Reason
                                                                                       && body.EnumerateObject().Count() == 3;
                         var code = refuse ? 5000 : valid ? 0 : 4000;
                         receipts.Add(new { path = context.Request.Path.Value, body, onlineCode = code, confirmVersion = code == 0 ? version : null });
                         if (code == 0)
                         {
                             effective++;
                         }

                         var ack = new { Code = code, Data = code == 0 ? new { ConfirmVersion = version } : null };
                         await context.Response.WriteAsJsonAsync(new { code = 0, data = JsonSerializer.Serialize(ack) });
                     }))
        {
            await app.StartAsync();
            await host.SeedAsync(source, host.ApplicationA, key, server, app.Urls.Single());
            await host.SeedAsync(source, host.ApplicationB, key + 100, server + 100, app.Urls.Single());

            async Task<JsonElement> Dispatch(string scenario, long businessKey, long serverId, int status, int calls, int accepted, int? code = null)
            {
                receipts.Clear();
                effective = 0;
                using (var request = new HttpRequestMessage(HttpMethod.Post, "/api/OnlineLiveOpsDispatch/Dispatch"))
                {
                    request.Headers.Add("X-Application-Id", host.ApplicationA.ToString());
                    request.Content = JsonContent.Create(new { source, businessKey, serverId, reason = Reason, unlistedMarker = "must-stay-local" });
                    using (var reply = await host.Member.SendAsync(request))
                    {
                        var result = await reply.Content.ReadFromJsonAsync<JsonElement>();
                        var actualCode = result.GetProperty("code").GetInt32();
                        var data = result.TryGetProperty("data", out var value) ? value : default;
                        // 仅保留合成目标、线协议正文与业务回执，TRX 内不记录登录令牌或账号密码。
                        output.WriteLine("DISPATCH " + JsonSerializer.Serialize(new
                        {
                            source, action, scenario, businessKey, serverId, reason = Reason,
                            outbound = receipts, requests = receipts.Count, effective, http = (int)reply.StatusCode, code = actualCode,
                            data = data.ValueKind == JsonValueKind.Object ? (JsonElement?)data : null
                        }));
                        Assert.Equal(status, (int)reply.StatusCode);
                        if (code.HasValue)
                        {
                            Assert.Equal(code.Value, actualCode);
                        }
                        else
                        {
                            Assert.NotEqual(0, actualCode);
                        }

                        Assert.Equal(calls, receipts.Count);
                        Assert.Equal(accepted, effective);
                        return data;
                    }
                }
            }

            // 每组使用正式 Web 的默认限流；跨用例等待上一个一秒窗口结束。
            await Task.Delay(TimeSpan.FromSeconds(1));
            await host.SetGrantAsync(false);
            await Dispatch("no-grant", key, server, 403, 0, 0);
            await host.SetGrantAsync(true);
            await Dispatch("other-source", key + 100, server, 404, 0, 0, 20000001);
            await Dispatch("other-server", key, server + 100, 404, 0, 0, 20000001);
            if (source == 5)
            {
                await Dispatch("draft", key, server, 400, 0, 0, 31400005);
                await host.SeedMailAsync(host.ApplicationA, key + 300, server, MailCampaignPublishStatus.Revoked);
                await Dispatch("revoked-campaign", key + 300, server, 400, 0, 0, 31400005);
                var published = await host.PublishMailAsync(key);
                Assert.Equal(1, firstPublications);
                Assert.Equal("7", DispatchPostgresWebHost.Property(published, "Version").ToString());
                output.WriteLine("PUBLICATION " + JsonSerializer.Serialize(new
                {
                    source, key, server, outbound = receipts,
                    requests = firstPublications, http = 200, code = 0, data = published
                }));
                await host.SeedAsync(source, host.ApplicationA, key + 200, server + 200, app.Urls.Single());
                await Dispatch("different-owned-server", key, server + 200, 400, 0, 0);
            }
            else
            {
                refuse = true;
                await Dispatch("remote-rejection", key, server, 400, 1, 0, 32400003);
                refuse = false;
            }

            var merged = source == 5;
            var positive = await Dispatch("positive", key, server, 200, merged ? 0 : 1, merged ? 0 : 1, 0);
            Assert.Equal(key.ToString(), DispatchPostgresWebHost.Property(positive, "businessKey").ToString());
            Assert.Equal(action, DispatchPostgresWebHost.Property(positive, "dispatchChannel").GetString());
            Assert.Equal(merged, DispatchPostgresWebHost.Property(positive, "merged").GetBoolean());
            Assert.Equal(merged ? "7" : version, DispatchPostgresWebHost.Property(positive, "onlineConfirmVersion").GetString());
            if (merged)
            {
                var repeated = await Dispatch("repeat-merge", key, server, 200, 0, 0, 0);
                Assert.True(DispatchPostgresWebHost.Property(repeated, "Merged").GetBoolean());
                Assert.Equal("7", DispatchPostgresWebHost.Property(repeated, "OnlineConfirmVersion").GetString());
                Assert.Equal(1, firstPublications);
            }

            await host.SetGrantAsync(false);
            await Dispatch("revoked-grant", key, server, 403, 0, 0);
        }
    }
}
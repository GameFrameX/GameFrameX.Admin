using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.HttpTesting;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Application.CommerceCenter.GamePlayerOrderFulfillment;
using GameFrameX.Application.Dashboard.GameHome;
using GameFrameX.Core.Export;
using GameFrameX.Application.GmCenter.LiveOps.Dispatch;
using GameFrameX.Application.GmCenter.LiveOps.Dispatch.Dto;
using GameFrameX.Application.ServerCenter.Mail;
using GameFrameX.Entity.Business.Game.Online;
using GameFrameX.Entity.Game.Online;
using GameFrameX.Core.Service.File;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Game.Mail;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.System;
using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Foundation.Orm.Entity;
using GameFrameX.ObjectStorage.Abstract;
using GameFrameX.ObjectStorage.Local;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using static GameFrameX.Core.Tests.Application.AuthorizationPipelineDatabase;

namespace GameFrameX.Core.Tests.Application;

/// <summary>
/// 隔离 PostgreSQL 专项安全与功能回归：覆盖历史邮件详情、订单详情最小权限边界、以及新旧导出文件撤权后重取闭环。
/// </summary>
[Collection("MenuSeedCatalog")]
public sealed class PrioritySecurityIsolationPostgresTests : IClassFixture<PrioritySecurityIsolationPostgresTests.Fixture>
{
    private readonly Fixture _fixture;

    public PrioritySecurityIsolationPostgresTests(Fixture fixture)
    {
        _fixture = fixture;
    }

    [SkippableFact]
    public async Task HistoricalMailDetails_HideCrossAppUnownedAndBrokenArea_AndDistinguishActionForbidden()
    {
        _fixture.EnsureAvailable();
        var db = _fixture.Database.Db;
        var a = _fixture.ApplicationA;
        var b = _fixture.ApplicationB;
        var marker = Guid.NewGuid().ToString("N")[..8];

        var areaA = await InsertAsync(new GameAreaEntity { ApplicationId = a, Name = $"mail-area-a-{marker}", IsEnabled = true });
        var areaB = await InsertAsync(new GameAreaEntity { ApplicationId = b, Name = $"mail-area-b-{marker}", IsEnabled = true });
        var ownSent = await InsertAsync(new GameMailEntity
        {
            ApplicationId = a, AreaId = areaA.Id, Title = $"hist-mail-a-{marker}", SubTitle = "sub-a",
            Body = "secret-body-a", Status = GameMailStatus.Sent, IsAllPost = true, PlayerIdListJson = "[]", AttachmentsJson = "[]"
        });
        var foreignSent = await InsertAsync(new GameMailEntity
        {
            ApplicationId = b, AreaId = areaB.Id, Title = $"hist-mail-b-{marker}", SubTitle = "sub-b",
            Body = "secret-body-b", Status = GameMailStatus.Sent, IsAllPost = true, PlayerIdListJson = "[]", AttachmentsJson = "[]"
        });
        var brokenAreaMail = await InsertAsync(new GameMailEntity
        {
            ApplicationId = a, AreaId = areaB.Id, Title = $"hist-mail-broken-{marker}", SubTitle = "sub-broken",
            Body = "secret-body-broken", Status = GameMailStatus.Sent, IsAllPost = true, PlayerIdListJson = "[]", AttachmentsJson = "[]"
        });
        // 模拟历史无归属邮件，验证详情和列表均排除该记录。
        var unownedMail = await InsertAsync(new GameMailEntity
        {
            ApplicationId = 0, AreaId = areaA.Id, Title = $"hist-mail-legacy-{marker}", SubTitle = "sub-legacy",
            Body = "secret-body-legacy", Status = GameMailStatus.Sent, IsAllPost = true, PlayerIdListJson = "[]", AttachmentsJson = "[]"
        });

        var ownCampaign = await InsertAsync(new GameMailCampaignEntity
        {
            ApplicationId = a, AreaId = areaA.Id, Name = $"camp-a-{marker}", TitlesJson = "[]", ContentsJson = "[]",
            SenderNamesJson = "[]", AttachmentsJson = "[]", ServerIdsJson = "[]", ChannelIdsJson = "[]"
        });
        var foreignCampaign = await InsertAsync(new GameMailCampaignEntity
        {
            ApplicationId = b, AreaId = areaB.Id, Name = $"camp-b-{marker}", TitlesJson = "[]", ContentsJson = "[]",
            SenderNamesJson = "[]", AttachmentsJson = "[]", ServerIdsJson = "[]", ChannelIdsJson = "[]"
        });
        var brokenCampaign = await InsertAsync(new GameMailCampaignEntity
        {
            ApplicationId = a, AreaId = areaB.Id, Name = $"camp-broken-{marker}", TitlesJson = "[]", ContentsJson = "[]",
            SenderNamesJson = "[]", AttachmentsJson = "[]", ServerIdsJson = "[]", ChannelIdsJson = "[]"
        });

        var readerRole = await _fixture.Database.SeedRoleAsync($"mail-detail-reader-{marker}", RoleUsageEnum.ApplicationTemplate, false);
        var pageOnlyRole = await _fixture.Database.SeedRoleAsync($"mail-page-only-{marker}", RoleUsageEnum.ApplicationTemplate, false);
        var readerUser = 61001L + Random.Shared.Next(1, 9000);
        var pageOnlyUser = readerUser + 1;
        await SeedBusinessUserAsync(readerUser, $"mail-reader-{marker}");
        await SeedBusinessUserAsync(pageOnlyUser, $"mail-pageonly-{marker}");
        await _fixture.Database.SeedMembershipAsync(a, readerUser, readerRole);
        await _fixture.Database.SeedMembershipAsync(a, pageOnlyUser, pageOnlyRole);

        await GrantAsync(readerRole, "api/gameMail/page");
        await GrantAsync(readerRole, "api/gameMail/detail", "GET");
        await GrantAsync(readerRole, "api/gameMailCampaign/page");
        await GrantAsync(readerRole, "api/gameMailCampaign/detail", "GET");
        await GrantAsync(pageOnlyRole, "api/gameMail/page");

        using (var client = _fixture.CreateClient())
        {
            // 1) 正例：本应用历史已发送邮件详情与列表一致，响应不泄露应用归属字段。
            using (var ownDetail = await _fixture.SendAsync(client, HttpMethod.Get, $"api/gameMail/detail?id={ownSent.Id}", readerUser, applicationId: a))
            {
                Assert.Equal(HttpStatusCode.OK, ownDetail.StatusCode);
                var ownText = await ownDetail.Content.ReadAsStringAsync();
                Assert.Contains($"hist-mail-a-{marker}", ownText);
                Assert.Contains("secret-body-a", ownText);
                Assert.DoesNotContain("applicationId", ownText, StringComparison.OrdinalIgnoreCase);

                var pageResult = await ReadDataAsync(await _fixture.SendAsync(client, "api/gameMail/page", readerUser, new { searchKey = marker, page = 1, pageSize = 20 }, applicationId: a));
                Assert.Equal(1, pageResult.GetProperty(nameof(SqlSugarPagedList<object>.Total)).GetInt32());
                Assert.Equal(ownSent.Id.ToString(), Assert.Single(pageResult.GetProperty(nameof(SqlSugarPagedList<object>.Items)).EnumerateArray()).GetProperty(nameof(EntityBase.Id)).ToString());

                // 2) 跨应用、历史无归属、损坏区服关联详情必须与“不存在”完全一致，不泄露标题/内容/存在性。
                using (var absentDetail = await _fixture.SendAsync(client, HttpMethod.Get, "api/gameMail/detail?id=999999999999", readerUser, applicationId: a))
                {
                    Assert.Equal(HttpStatusCode.NotFound, absentDetail.StatusCode);
                    var absentJson = await absentDetail.Content.ReadFromJsonAsync<JsonElement>();
                    foreach (var targetId in new[] { foreignSent.Id, brokenAreaMail.Id, unownedMail.Id })
                    {
                        using (var hidden = await _fixture.SendAsync(client, HttpMethod.Get, $"api/gameMail/detail?id={targetId}", readerUser, applicationId: a))
                        {
                            Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
                            var text = await hidden.Content.ReadAsStringAsync();
                            Assert.DoesNotContain("secret-body-", text);
                            Assert.DoesNotContain($"hist-mail-b-{marker}", text);
                            Assert.DoesNotContain($"hist-mail-broken-{marker}", text);
                            var json = JsonDocument.Parse(text).RootElement;
                            Assert.Equal(absentJson.GetProperty("code").GetRawText(), json.GetProperty("code").GetRawText());
                            Assert.Equal(absentJson.GetProperty("message").GetString(), json.GetProperty("message").GetString());
                        }
                    }

                    // 3) 运营邮件活动详情同样保持列表与详情一致。
                    using (var ownCampResp = await _fixture.SendAsync(client, HttpMethod.Get, $"api/gameMailCampaign/detail?id={ownCampaign.Id}", readerUser, applicationId: a))
                    {
                        Assert.Equal(HttpStatusCode.OK, ownCampResp.StatusCode);
                        foreach (var targetId in new[] { foreignCampaign.Id, brokenCampaign.Id })
                        {
                            using (var hidden = await _fixture.SendAsync(client, HttpMethod.Get, $"api/gameMailCampaign/detail?id={targetId}", readerUser, applicationId: a))
                            {
                                Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
                            }
                        }

                        // 4) 明确区分缺动作权限（403）与无应用授权（404）。
                        using (var noAction = await _fixture.SendAsync(client, HttpMethod.Get, $"api/gameMail/detail?id={ownSent.Id}", pageOnlyUser, applicationId: a))
                        {
                            Assert.Equal(HttpStatusCode.Forbidden, noAction.StatusCode);
                            using (var noAppGrant = await _fixture.SendAsync(client, HttpMethod.Get, $"api/gameMail/detail?id={ownSent.Id}", Outsider, applicationId: a))
                            {
                                Assert.Equal(HttpStatusCode.NotFound, noAppGrant.StatusCode);

                                // 5) 发信路径对跨应用与不存在统一 404，且拒绝无副作用。
                                using (var sendMissing = await _fixture.SendAsync(client, "api/gameMail/send", OperatorA, new { id = 999999999999L }, applicationId: a))
                                {
                                    using (var sendCross = await _fixture.SendAsync(client, "api/gameMail/send", OperatorA, new { id = foreignSent.Id }, applicationId: a))
                                    {
                                        Assert.Equal(HttpStatusCode.NotFound, sendMissing.StatusCode);
                                        Assert.Equal(HttpStatusCode.NotFound, sendCross.StatusCode);
                                        Assert.Equal(
                                            (await sendMissing.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetRawText(),
                                            (await sendCross.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetRawText());
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    [SkippableFact]
    public async Task OrderDetailAndBoundaries_HideCrossApp_AndBlockReadOnlyEscalation()
    {
        _fixture.EnsureAvailable();
        var a = _fixture.ApplicationA;
        var b = _fixture.ApplicationB;
        var marker = Guid.NewGuid().ToString("N")[..8];

        var areaA = await InsertAsync(new GameAreaEntity { ApplicationId = a, Name = $"ord-area-a-{marker}", IsEnabled = true });
        var areaB = await InsertAsync(new GameAreaEntity { ApplicationId = b, Name = $"ord-area-b-{marker}", IsEnabled = true });
        var orderA = await InsertAsync(new GamePlayerOrderEntity
        {
            ApplicationId = a, AreaId = areaA.Id, OrderId = $"ORD-A-{marker}", Amount = 111, Status = GamePlayerOrderStatusEnum.NotShipped, PlayerId = "101", AccountId = "101"
        });
        var orderB = await InsertAsync(new GamePlayerOrderEntity
        {
            ApplicationId = b, AreaId = areaB.Id, OrderId = $"ORD-B-{marker}", Amount = 222, Status = GamePlayerOrderStatusEnum.NotShipped, PlayerId = "102", AccountId = "102"
        });
        var brokenOrder = await InsertAsync(new GamePlayerOrderEntity
        {
            ApplicationId = b, AreaId = areaA.Id, OrderId = $"ORD-BROKEN-{marker}", Amount = 444, Status = GamePlayerOrderStatusEnum.NotShipped, PlayerId = "102", AccountId = "102"
        });
        // 模拟历史无归属订单，验证读取操作拒绝返回其内容。
        var unownedOrder = await InsertAsync(new GamePlayerOrderEntity
        {
            ApplicationId = 0, AreaId = areaB.Id, OrderId = $"ORD-LEGACY-{marker}", Amount = 333, Status = GamePlayerOrderStatusEnum.NotShipped, PlayerId = "102", AccountId = "102"
        });
        var ledgerA = await InsertAsync(new GamePlayerOrderFulfillmentEntity
        {
            ApplicationId = a, OrderId = orderA.Id, AreaId = areaA.Id, IdempotencyKey = $"ful-a-{marker}"
        });
        var ledgerB = await InsertAsync(new GamePlayerOrderFulfillmentEntity
        {
            ApplicationId = b, OrderId = orderB.Id, AreaId = areaB.Id, IdempotencyKey = $"ful-b-{marker}"
        });
        var brokenLedgerB = await InsertAsync(new GamePlayerOrderFulfillmentEntity
        {
            ApplicationId = b, OrderId = orderB.Id, AreaId = areaA.Id, IdempotencyKey = $"ful-broken-{marker}"
        });

        var orderReaderRole = await _fixture.Database.SeedRoleAsync($"order-readonly-{marker}", RoleUsageEnum.ApplicationTemplate, false);
        var exportOnlyRole = await _fixture.Database.SeedRoleAsync($"order-export-only-{marker}", RoleUsageEnum.ApplicationTemplate, false);
        var orderReader = 71001L + Random.Shared.Next(1, 9000);
        var exportOnlyUser = orderReader + 1;
        await SeedBusinessUserAsync(orderReader, $"order-reader-{marker}");
        await SeedBusinessUserAsync(exportOnlyUser, $"order-exportonly-{marker}");
        await _fixture.Database.SeedMembershipAsync(b, orderReader, orderReaderRole);
        await _fixture.Database.SeedMembershipAsync(b, exportOnlyUser, exportOnlyRole);

        await GrantAsync(orderReaderRole, "api/gamePlayerOrder/page");
        await GrantAsync(orderReaderRole, "api/gamePlayerOrder/detail", "GET");
        await GrantAsync(orderReaderRole, "api/gamePlayerOrderFulfillment/page");
        await GrantAsync(orderReaderRole, "api/gamePlayerOrderFulfillment/detail", "GET");
        await GrantAsync(exportOnlyRole, "api/gamePlayerOrder/export");

        using (var client = _fixture.CreateClient())
        {
            // 1) B 订单只读角色可见 B 订单详情，跨应用/无归属/损坏父链均与不存在一致。
            using (var ownDetail = await _fixture.SendAsync(client, HttpMethod.Get, $"api/gamePlayerOrder/detail?id={orderB.Id}", orderReader, applicationId: b))
            {
                Assert.Equal(HttpStatusCode.OK, ownDetail.StatusCode);
                Assert.Contains($"ORD-B-{marker}", await ownDetail.Content.ReadAsStringAsync());

                using (var absentDetail = await _fixture.SendAsync(client, HttpMethod.Get, "api/gamePlayerOrder/detail?id=999999999999", orderReader, applicationId: b))
                {
                    Assert.Equal(HttpStatusCode.NotFound, absentDetail.StatusCode);
                    var absentJson = await absentDetail.Content.ReadFromJsonAsync<JsonElement>();
                    foreach (var hiddenId in new[] { orderA.Id, brokenOrder.Id, unownedOrder.Id })
                    {
                        using (var hidden = await _fixture.SendAsync(client, HttpMethod.Get, $"api/gamePlayerOrder/detail?id={hiddenId}", orderReader, applicationId: b))
                        {
                            Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
                            var text = await hidden.Content.ReadAsStringAsync();
                            Assert.DoesNotContain($"ORD-A-{marker}", text);
                            Assert.DoesNotContain($"ORD-BROKEN-{marker}", text);
                            var json = JsonDocument.Parse(text).RootElement;
                            Assert.Equal(absentJson.GetProperty("code").GetRawText(), json.GetProperty("code").GetRawText());
                            Assert.Equal(absentJson.GetProperty("message").GetString(), json.GetProperty("message").GetString());
                        }
                    }

                    // 2) 发货账本详情同样校验应用归属与有效区服。
                    using (var ownLedger = await _fixture.SendAsync(client, HttpMethod.Get, $"api/gamePlayerOrderFulfillment/detail?id={ledgerB.Id}", orderReader, applicationId: b))
                    {
                        Assert.Equal(HttpStatusCode.OK, ownLedger.StatusCode);
                        foreach (var hiddenId in new[] { ledgerA.Id, brokenLedgerB.Id })
                        {
                            using (var hidden = await _fixture.SendAsync(client, HttpMethod.Get, $"api/gamePlayerOrderFulfillment/detail?id={hiddenId}", orderReader, applicationId: b))
                            {
                                Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
                            }
                        }

                        // 3) 订单只读角色不能触发发信、导出、手工发货、汇总或越权授权。
                        Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, "api/gameMail/send", orderReader, new { id = 1L }, applicationId: b)).StatusCode);
                        Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, "api/gamePlayerOrder/export", orderReader, ExportPayload(), applicationId: b)).StatusCode);
                        Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, "api/gamePlayerOrder/send", orderReader, new { id = orderB.Id }, applicationId: b)).StatusCode);
                        Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, "api/gamePlayerOrder/summary", orderReader, new { }, applicationId: b)).StatusCode);
                        Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, "api/applicationMember/grant", orderReader, new { applicationId = b, userId = orderReader, roleIds = new[] { orderReaderRole } }, applicationId: b)).StatusCode);

                        // 4) 仅授 export 而不授 page 读取权，不能绕过查看边界导出订单。
                        Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, "api/gamePlayerOrder/export", exportOnlyUser, ExportPayload(), applicationId: b)).StatusCode);
                    }
                }
            }
        }
    }

    [SkippableFact]
    public async Task ExportedFiles_NewAndLegacy_EnforceLiveRevocationWithoutStaticLeak_AndRetainShipment()
    {
        _fixture.EnsureAvailable();
        var db = _fixture.Database.Db;
        var a = _fixture.ApplicationA;
        var b = _fixture.ApplicationB;
        var marker = Guid.NewGuid().ToString("N")[..8];

        await using (var gameServerStub = await LoopbackFulfillmentStub.StartAsync())
        {
            var webRoot = Path.Combine(Path.GetTempPath(), $"u15-export-revoke-{marker}");
            Directory.CreateDirectory(webRoot);

            var staticBuilder = WebApplication.CreateBuilder(new WebApplicationOptions { WebRootPath = webRoot });
            staticBuilder.WebHost.UseUrls("http://127.0.0.1:0");
            staticBuilder.Services.AddSingleton<ISqlSugarClient>(db);
            await using (var staticApp = staticBuilder.Build())
            {
                ManagedFileStaticAccess.UseManagedFileStaticAccess(staticApp);
                StaticFileExtensions.UseStaticFiles(staticApp);
                LocalObjectStorageAdapter.Configure(staticApp.Environment);
                await staticApp.StartAsync();

                var createdFileIds = new List<long>();
                try
                {
                    var areaA = await InsertAsync(new GameAreaEntity { ApplicationId = a, Name = $"exp-area-a-{marker}", HttpManageUrl = gameServerStub.Url, IsEnabled = true });
                    var areaB = await InsertAsync(new GameAreaEntity { ApplicationId = b, Name = $"exp-area-b-{marker}", HttpManageUrl = gameServerStub.Url, IsEnabled = true });
                    var playerB = await InsertAsync(new GamePlayerEntity { AreaId = areaB.Id, UserId = 9001, Name = $"player-b-{marker}", IsSandbox = true, AllRecharge = 0 });
                    // 快照与建单方摘要同源计算：投递器只放行摘要一致的订单内容。
                    const string snapshot = "{\"RewardsItem\":[{\"Id\":1,\"Count\":1}]}";
                    var snapshotDigest = FulfillmentItems.CanonicalDigest(snapshot);
                    await InsertAsync(new GamePlayerOrderEntity
                    {
                        ApplicationId = a, AreaId = areaA.Id, OrderId = $"EXPORT-SECRET-A-{marker}", Amount = 500,
                        Status = GamePlayerOrderStatusEnum.NotShipped, PlayerId = "9000", AccountId = "9000", Content = snapshot, GrantDigest = snapshotDigest
                    });
                    var orderB = await InsertAsync(new GamePlayerOrderEntity
                    {
                        ApplicationId = b, AreaId = areaB.Id, OrderId = $"EXPORT-VISIBLE-B-{marker}", Amount = 600,
                        Status = GamePlayerOrderStatusEnum.NotShipped, PlayerId = playerB.Id.ToString(), AccountId = "9001", IsSandbox = true,
                        Content = snapshot, GrantDigest = snapshotDigest, ProductId = "941500501"
                    });

                    var operatorRole = await _fixture.Database.SeedRoleAsync($"order-exp-ship-{marker}", RoleUsageEnum.ApplicationTemplate, false);
                    var operatorUser = 81001L + Random.Shared.Next(1, 9000);
                    await SeedBusinessUserAsync(operatorUser, $"order-op-{marker}");
                    await _fixture.Database.SeedMembershipAsync(b, operatorUser, operatorRole);
                    await GrantAsync(operatorRole, "api/gamePlayerOrder/page");
                    await GrantAsync(operatorRole, "api/gamePlayerOrder/detail", "GET");
                    var exportMenuId = await GrantAsync(operatorRole, "api/gamePlayerOrder/export");
                    await GrantAsync(operatorRole, "api/gamePlayerOrder/send");

                    using (var client = _fixture.CreateClient())
                    {
                        using (var staticClient = new HttpClient { BaseAddress = new Uri(staticApp.Urls.Single()) })
                        {
                            // 1) 新格式导出：导出订单成功，返回受控文件标识与受控重取路径（无静态直链），工作簿仅含 B 订单。
                            using (var exportResp = await _fixture.SendAsync(client, "api/gamePlayerOrder/export", operatorUser, ExportPayload(), applicationId: b))
                            {
                                Assert.Equal(HttpStatusCode.OK, exportResp.StatusCode);
                                Assert.True(exportResp.Headers.TryGetValues(ExportFilePersistence.ExportFileIdHeader, out var idHeaders), "导出响应必须返回 X-Export-File-Id");
                                Assert.True(exportResp.Headers.TryGetValues(ExportFilePersistence.ExportDownloadPathHeader, out var pathHeaders), "导出响应必须返回 X-Export-Download-Path");
                                var newFileId = long.Parse(idHeaders.Single());
                                var downloadPath = pathHeaders.Single();
                                createdFileIds.Add(newFileId);
                                Assert.Equal($"/api/File/ExportDownload?id={newFileId}", downloadPath);
                                var exportText = ReadXlsxText(await exportResp.Content.ReadAsByteArrayAsync());
                                Assert.Contains($"EXPORT-VISIBLE-B-{marker}", exportText);
                                Assert.DoesNotContain($"EXPORT-SECRET-A-{marker}", exportText);

                                var persistedNewFile = await db.Queryable<FileEntity>().ClearFilter().FirstAsync(row => row.Id == newFileId);
                                Assert.NotNull(persistedNewFile);
                                Assert.Equal("Application", persistedNewFile.FileScope);
                                Assert.Equal(b, persistedNewFile.ApplicationId);
                                Assert.Equal("gamePlayerOrder", persistedNewFile.SourceModule);
                                Assert.Equal(string.Empty, persistedNewFile.Url);

                                // 2) 准备旧格式导出文件：
                                //    (a) 已迁移带应用归属、StorageConfigId=null 的本地 legacy 导出文件（旧主机绝对 URL）
                                //    (b) 未迁移/缺元数据（FileScope=Unknown 或 null / SourceModule 为空）的旧文件记录
                                //    (c) 磁盘孤儿旧导出文件（无 FileEntity 记录、非数字文件名）
                                var legacyDir = Path.Combine(webRoot, "Upload", "LegacyExport");
                                Directory.CreateDirectory(legacyDir);
                                var legacyMigrated = await InsertAsync(new FileEntity
                                {
                                    ApplicationId = b, FileScope = "Application", SourceModule = "gamePlayerOrder", StorageConfigId = null,
                                    Provider = "local", FilePath = "Upload/LegacyExport", FileName = $"legacy_orders_b_{marker}", Suffix = ".xlsx",
                                    Url = $"http://legacy-admin.internal:20802/Upload/LegacyExport/legacy_orders_b_{marker}.xlsx"
                                });
                                createdFileIds.Add(legacyMigrated.Id);
                                await File.WriteAllTextAsync(Path.Combine(legacyDir, $"{legacyMigrated.Id}.xlsx"), $"LEGACY-MIGRATED-B-{marker}");
                                await File.WriteAllTextAsync(Path.Combine(legacyDir, $"legacy_orders_b_{marker}.xlsx"), $"LEGACY-NAMED-B-{marker}");

                                var legacyUnknown = await InsertAsync(new FileEntity
                                {
                                    ApplicationId = null, FileScope = "Unknown", SourceModule = null, StorageConfigId = null,
                                    Provider = "local", FilePath = "Upload/LegacyExport", FileName = $"legacy_unknown_{marker}", Suffix = ".xlsx",
                                    Url = $"/Upload/LegacyExport/legacy_unknown_{marker}.xlsx"
                                });
                                createdFileIds.Add(legacyUnknown.Id);
                                await File.WriteAllTextAsync(Path.Combine(legacyDir, $"{legacyUnknown.Id}.xlsx"), "LEGACY-UNKNOWN-BYTES");

                                // 构造缺少作用域的存量文件，同时验证受控下载和静态访问。
                                var missingScope = await InsertAsync(new FileEntity
                                {
                                    ApplicationId = null, FileScope = null, SourceModule = string.Empty, StorageConfigId = null,
                                    Provider = "local", FilePath = "Upload/LegacyExport", FileName = $"legacy_null_{marker}", Suffix = ".xlsx",
                                    Url = $"/Upload/LegacyExport/legacy_null_{marker}.xlsx"
                                });
                                createdFileIds.Add(missingScope.Id);
                                await File.WriteAllTextAsync(Path.Combine(legacyDir, $"{missingScope.Id}.xlsx"), "LEGACY-PRIVATE-BYTES");

                                // 应用文件缺少来源时，不能据此取得导出文件。
                                var missingSource = await InsertAsync(new FileEntity
                                {
                                    ApplicationId = b, FileScope = "Application", SourceModule = null, StorageConfigId = null,
                                    Provider = "local", FilePath = "Upload/LegacyExport", FileName = $"legacy_nosource_{marker}", Suffix = ".xlsx",
                                    Url = $"/Upload/LegacyExport/legacy_nosource_{marker}.xlsx"
                                });
                                createdFileIds.Add(missingSource.Id);
                                await File.WriteAllTextAsync(Path.Combine(legacyDir, $"{missingSource.Id}.xlsx"), "LEGACY-PRIVATE-BYTES");

                                var legacyRegularFile = await InsertAsync(new FileEntity
                                {
                                    ApplicationId = b, FileScope = "Application", SourceModule = "file", StorageConfigId = null,
                                    Provider = "local", FilePath = "Upload/LegacyExport", FileName = $"legacy_regular_{marker}", Suffix = ".xlsx",
                                    Url = $"/Upload/LegacyExport/legacy_regular_{marker}.xlsx"
                                });
                                createdFileIds.Add(legacyRegularFile.Id);
                                await File.WriteAllTextAsync(Path.Combine(legacyDir, $"{legacyRegularFile.Id}.xlsx"), "LEGACY-REGULAR-BYTES");
                                var orphanUploadPath = Path.Combine(legacyDir, $"20250101_orphan_orders_{marker}.xlsx");
                                await File.WriteAllTextAsync(orphanUploadPath, "ORPHAN-LEGACY-BYTES");

                                // 3) 撤权前：新导出文件与已迁移旧导出文件均可受控重取；缺元数据旧文件拒绝；跨应用与静态直链全拒绝。
                                using (var reNew = await _fixture.SendAsync(client, HttpMethod.Get, downloadPath.TrimStart('/'), operatorUser, applicationId: b))
                                {
                                    Assert.Equal(HttpStatusCode.OK, reNew.StatusCode);
                                    Assert.Equal("no-store", reNew.Headers.CacheControl?.ToString());
                                    var bytes = await reNew.Content.ReadAsByteArrayAsync();
                                    Assert.Contains($"EXPORT-VISIBLE-B-{marker}", ReadXlsxText(bytes));
                                    Assert.DoesNotContain($"EXPORT-SECRET-A-{marker}", ReadXlsxText(bytes));
                                }

                                using (var reLegacy = await _fixture.SendAsync(client, HttpMethod.Get, $"api/file/exportDownload?id={legacyMigrated.Id}", operatorUser, applicationId: b))
                                {
                                    Assert.Equal(HttpStatusCode.OK, reLegacy.StatusCode);
                                    Assert.Equal($"LEGACY-MIGRATED-B-{marker}", await reLegacy.Content.ReadAsStringAsync());
                                }

                                // 缺元数据旧文件不可因缺少字段而走 fallback 放行。
                                Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, HttpMethod.Get, $"api/file/exportDownload?id={legacyUnknown.Id}", operatorUser, applicationId: b)).StatusCode);
                                Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, HttpMethod.Get, $"api/file/exportDownload?id={missingScope.Id}", operatorUser, applicationId: b)).StatusCode);
                                Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, HttpMethod.Get, $"api/file/exportDownload?id={missingSource.Id}", operatorUser, applicationId: b)).StatusCode);
                                Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, HttpMethod.Get, $"api/file/exportDownload?id={legacyRegularFile.Id}", operatorUser, applicationId: b)).StatusCode);
                                Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, HttpMethod.Get, downloadPath.TrimStart('/'), OperatorA, applicationId: a)).StatusCode);
                                Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, HttpMethod.Get, $"api/file/exportDownload?id={legacyMigrated.Id}", OperatorA, applicationId: a)).StatusCode);

                                // 静态直链（新导出文件、旧主机 URL 映射的已迁移旧文件、未知归属旧文件、磁盘孤儿旧导出文件）一律 404。
                                foreach (var staticUrl in new[]
                                         {
                                             $"/Export/gamePlayerOrder/{newFileId}.xlsx",
                                             $"/Upload/LegacyExport/{legacyMigrated.Id}.xlsx",
                                             $"/Upload/LegacyExport/legacy_orders_b_{marker}.xlsx",
                                             $"/Upload/LegacyExport/{legacyUnknown.Id}.xlsx",
                                             $"/Upload/LegacyExport/{missingScope.Id}.xlsx",
                                             $"/Upload/LegacyExport/{missingSource.Id}.xlsx",
                                             $"/Upload/LegacyExport/20250101_orphan_orders_{marker}.xlsx"
                                         })
                                {
                                    Assert.Equal(HttpStatusCode.NotFound, (await staticClient.GetAsync(staticUrl)).StatusCode);
                                }

                                // 4) 仅撤销导出权限（保留 page/detail/send）：旧会话重取新导出文件与旧导出文件均 403，发货仍 200 且落账。
                                await db.Deleteable<RoleMenuEntity>().Where(rm => rm.RoleId == operatorRole && rm.MenuId == exportMenuId).ExecuteCommandAsync();
                                InvalidateMenuCache();

                                Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, HttpMethod.Get, downloadPath.TrimStart('/'), operatorUser, applicationId: b)).StatusCode);
                                Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, HttpMethod.Get, $"api/file/exportDownload?id={legacyMigrated.Id}", operatorUser, applicationId: b)).StatusCode);
                                Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, "api/gamePlayerOrder/export", operatorUser, ExportPayload(), applicationId: b)).StatusCode);

                                using (var shipResp = await _fixture.SendAsync(client, "api/gamePlayerOrder/send", operatorUser, new { id = orderB.Id }, applicationId: b))
                                {
                                    Assert.Equal(HttpStatusCode.OK, shipResp.StatusCode);
                                }

                                Assert.Equal(1, gameServerStub.CallCount);
                                // 人工发货 = 一条人工补偿账本行入账：记操作人，不改订单状态、不累充。
                                var ledger = Assert.Single(await db.Queryable<GamePlayerOrderFulfillmentEntity>().Where(row => row.OrderId == orderB.Id).ToListAsync());
                                Assert.Equal(b, ledger.ApplicationId);
                                Assert.Equal(GamePlayerOrderFulfillmentTypeEnum.Compensate, ledger.Type);
                                Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, ledger.Status);
                                Assert.Equal(operatorUser, ledger.OperatorId);
                                Assert.False(string.IsNullOrEmpty(ledger.ReceiptId));
                                Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await db.Queryable<GamePlayerOrderEntity>().InSingleAsync(orderB.Id)).Status);
                                Assert.Equal(0, (await db.Queryable<GamePlayerEntity>().InSingleAsync(playerB.Id)).AllRecharge);

                                // 5) 撤销应用 B 成员授权：同一旧会话重取新旧文件与发货均 404。
                                await _fixture.Database.RevokeMembershipAsync(b, operatorUser);
                                Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, HttpMethod.Get, downloadPath.TrimStart('/'), operatorUser, applicationId: b)).StatusCode);
                                Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, HttpMethod.Get, $"api/file/exportDownload?id={legacyMigrated.Id}", operatorUser, applicationId: b)).StatusCode);
                                Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, "api/gamePlayerOrder/send", operatorUser, new { id = orderB.Id }, applicationId: b)).StatusCode);

                                // 6) 停用账号/匿名旧会话重取返回 401。
                                await db.Updateable<UserEntity>().SetColumns(u => u.IsEnabled == false).Where(u => u.Id == operatorUser).ExecuteCommandAsync();
                                Assert.Equal(HttpStatusCode.Unauthorized, (await _fixture.SendAsync(client, HttpMethod.Get, downloadPath.TrimStart('/'), operatorUser, applicationId: b)).StatusCode);
                                using (var anonReq = new HttpRequestMessage(HttpMethod.Get, downloadPath))
                                {
                                    anonReq.Headers.Add("X-Application-Id", b.ToString());
                                    Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(anonReq)).StatusCode);
                                }
                            }
                        }
                    }
                }
                finally
                {
                    if (createdFileIds.Count > 0)
                    {
                        await db.Deleteable<FileEntity>().Where(row => createdFileIds.Contains(row.Id)).ExecuteCommandAsync();
                    }

                    await staticApp.StopAsync();
                    if (Directory.Exists(webRoot))
                    {
                        Directory.Delete(webRoot, true);
                    }
                }
            }
        }
    }

    private static object ExportPayload()
    {
        return new
        {
            query = new { page = 1, pageSize = 20 },
            columns = new[]
            {
                new { field = "OrderId", header = "第三方订单id" },
                new { field = "Amount", header = "金钱数量(分)" }
            },
            range = 0
        };
    }

    private static string ReadXlsxText(byte[] xlsxBytes)
    {
        using (var stream = new MemoryStream(xlsxBytes, false))
        {
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                var builder = new StringBuilder();
                foreach (var entry in archive.Entries)
                {
                    if (!entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (!entry.FullName.StartsWith("xl/worksheets/", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(entry.FullName, "xl/sharedStrings.xml", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
                    {
                        builder.AppendLine(reader.ReadToEnd());
                    }
                }

                return builder.ToString();
            }
        }
    }

    private Task SeedBusinessUserAsync(long id, string account)
    {
        return InsertAsync(new UserEntity
        {
            Id = id, Account = account, RealName = account, NickName = account, Password = "test", IsEnabled = true, IsDeleted = false
        });
    }

    private async Task<long> GrantAsync(long roleId, string route, string method = "POST")
    {
        var normalized = route.ToLowerInvariant();
        var endpoint = await _fixture.Database.Db.Queryable<GlobalApiEndpointEntity>()
            .FirstAsync(e => e.RoutePath == normalized && e.HttpMethod == method);
        Assert.NotNull(endpoint);
        var menu = await InsertAsync(new GlobalMenuEntity
        {
            Key = Guid.NewGuid().ToString("N"), Permission = route, Type = MenuTypeEnum.Button, IsEnabled = true
        });
        await InsertAsync(new GlobalMenuEndpointEntity { MenuId = menu.Id, EndpointId = endpoint.Id });
        await InsertAsync(new RoleMenuEntity { RoleId = roleId, MenuId = menu.Id });
        InvalidateMenuCache();
        return menu.Id;
    }

    private void InvalidateMenuCache()
    {
        using (var scope = _fixture.App.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<Service.Menu.GlobalMenuService>().InvalidateEndpointPermissionMap();
        }
    }

    private async Task<T> InsertAsync<T>(T row) where T : class, new()
    {
        foreach (var property in typeof(T).GetProperties().Where(p => p.CanWrite && p.PropertyType == typeof(string)))
        {
            if (property.GetValue(row) == null && !OrderPackageFixture.IsNullableString(property))
            {
                property.SetValue(row, string.Empty);
            }
        }

        if (row is GamePlayerOrderEntity order)
        {
            await OrderPackageFixture.BindAsync(_fixture.Database.Db, order);
        }

        await _fixture.Database.Db.Insertable(row).ExecuteCommandAsync();
        return row;
    }

    private static async Task<JsonElement> ReadDataAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{response.StatusCode}: {text}");
        var root = JsonDocument.Parse(text).RootElement;
        Assert.Equal(0, root.GetProperty("code").GetInt32());
        return root.GetProperty("data").Clone();
    }

    private sealed class LoopbackFulfillmentStub : IAsyncDisposable
    {
        private WebApplication _app = null!;
        public string Url => _app.Urls.Single();
        public int CallCount { get; private set; }


        public static async Task<LoopbackFulfillmentStub> StartAsync()
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            var stub = new LoopbackFulfillmentStub();
            stub._app = IsolatedControllerHost<PlayerDeliveryTestController>.Build<RequestDelegate>(builder, async context =>
            {
                stub.CallCount += 1;
                // 发货线协议应答：统一信封，data 字符串内是终局已发放回执，回显请求的意图键与订单公开单号。
                using (var payload = await JsonDocument.ParseAsync(context.Request.Body))
                {
                    var fields = payload.RootElement.EnumerateObject().ToDictionary(field => field.Name, field => field.Value, StringComparer.OrdinalIgnoreCase);
                    var receipt = JsonSerializer.Serialize(new
                    {
                        granted = true,
                        final = true,
                        receiptId = Guid.NewGuid().ToString("D"),
                        committedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                        orderId = fields["OrderId"].GetString(),
                        grantDigest = fields["GrantDigest"].GetString(),
                        idempotencyKey = fields["IdempotencyKey"].GetString(),
                        items = new Dictionary<int, long> { [1] = 1 }
                    });
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync(HttpJsonResultData<string>.Success(receipt).ToString());
                }
            });
            await stub._app.StartAsync();
            return stub;
        }

        public ValueTask DisposeAsync()
        {
            return _app.DisposeAsync();
        }
    }

    public sealed class Fixture : AuthorizationPipelineTestSuite.PipelineFixture
    {
        public Fixture() : base("u15_priority_sec")
        {
        }

        protected override void ConfigureServices(IServiceCollection services)
        {
            Database.Db.CodeFirst.InitTables(typeof(GameUserEntity).Assembly.GetTypes().Where(t => t.GetCustomAttributes(typeof(SugarTable), false).Length > 0).ToArray());
            services.AddHttpClient();
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton(ClientApi.FulfillmentTestOptions.Signed);
            services.AddScoped<FulfillmentClient>();
            services.AddScoped<GamePlayerOrderFulfillmentIntentService>();
            services.AddScoped<GamePlayerOrderFulfillmentDispatcher>();
            services.AddScoped<GamePlayerOrderRefundService>();
            services.AddScoped<GamePlayerOrderChannelRefundService>();
            services.AddScoped<IMailCampaignServerClient, MailCampaignServerClient>();
            services.AddSingleton<IOnlineLiveOpsDispatchService, NoOpLiveOpsDispatchService>();
            services.AddSingleton<IObjectStorageAdapter, LocalObjectStorageAdapter>();
            services.AddSingleton<IObjectStorageAdapterFactory, DefaultObjectStorageAdapterFactory>();
            services.AddControllersWithViews().PartManager.ApplicationParts.Add(new AssemblyPart(typeof(GameHomeService).Assembly));
        }
    }

    private sealed class NoOpLiveOpsDispatchService : IOnlineLiveOpsDispatchService
    {
        public Task<OnlineLiveOpsDispatchResponse> DispatchAsync(OnlineLiveOpsDispatchRequest input)
        {
            throw new NotSupportedException();
        }

        public Task EnsureSourceExistsAsync(LiveOpsSourceKind source, long businessKey)
        {
            throw new NotSupportedException();
        }

        public Task<OnlinePlayerSegmentSyncResponse> SyncSegmentToOnlineAsync(GameOnlinePlayerSegmentEntity segment, long serverId, string reason)
        {
            throw new NotSupportedException();
        }

        public Task<OnlineConfigRolloutDispatchResponse> PublishRolloutToOnlineAsync(GameOnlineConfigRolloutEntity rollout)
        {
            throw new NotSupportedException();
        }

        public Task<OnlineConfigRolloutDispatchResponse> RollbackRolloutToOnlineAsync(GameOnlineConfigRolloutEntity rollout)
        {
            throw new NotSupportedException();
        }
    }
}
using GameFrameX.Core.Tests.HttpTesting;
using System.Net;
using System.Net.Http.Json;
using GameFrameX.Application.NoticeCenter.GameMail;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Game.Mail;
using GameFrameX.Foundation.Orm.Entity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>真实授权入口与任务隔离 PostgreSQL，远端由仅监听环回的协议替身承载。</summary>
[Collection("MenuSeedCatalog")]
public sealed class MailMutationDeliveryTests : IClassFixture<OperationsMutationIsolationTests.Host>
{
    private readonly OperationsMutationIsolationTests.Host _host;

    public MailMutationDeliveryTests(OperationsMutationIsolationTests.Host host)
    {
        _host = host;
    }

    [SkippableTheory]
    [InlineData("send", "success")]
    [InlineData("publish", "success")]
    [InlineData("revoke", "success")]
    [InlineData("send", "unknown")]
    [InlineData("publish", "unknown")]
    [InlineData("revoke", "unknown")]
    [InlineData("send", "local-failure")]
    [InlineData("publish", "local-failure")]
    [InlineData("revoke", "local-failure")]
    public async Task ConcurrentAuthorizedAction_CallsRemoteOnce_AndNeverRetriesUnknownResult(string action, string outcome)
    {
        await ConcurrentAction(action, outcome, 0);
    }

    [SkippableTheory]
    [InlineData("send", "success")]
    [InlineData("publish", "success")]
    [InlineData("revoke", "success")]
    [InlineData("send", "unknown")]
    [InlineData("publish", "unknown")]
    [InlineData("revoke", "unknown")]
    [InlineData("send", "local-failure")]
    [InlineData("publish", "local-failure")]
    [InlineData("revoke", "local-failure")]
    public async Task LegacyNullVersion_ConcurrentAction_CallsRemoteOnce(string action, string outcome)
    {
        await ConcurrentAction(action, outcome, null);
    }

    private async Task ConcurrentAction(string action, string outcome, long? initialVersion)
    {
        _host.EnsureAvailable();
        await using (var remote = await Remote.Start(outcome))
        {
            var area = await _host.Db.Queryable<GameAreaEntity>().InSingleAsync(_host.AreaA);
            await _host.Db.Updateable<GameAreaEntity>().SetColumns(row => row.HttpManageUrl == remote.Url)
                .Where(row => row.Id == area.Id).ExecuteCommandAsync();
            EntityBase entity;
            string table;
            string stateColumn;
            if (action == "send")
            {
                var mail = NewMail(area.Id, initialVersion);
                await InsertWithStoredVersion(mail, initialVersion);
                entity = mail;
                table = _host.Db.EntityMaintenance.GetTableName<GameMailEntity>();
                stateColumn = "status";
            }
            else
            {
                var campaign = NewCampaign(area.Id, action, initialVersion);
                await InsertWithStoredVersion(campaign, initialVersion);
                entity = campaign;
                table = _host.Db.EntityMaintenance.GetTableName<GameMailCampaignEntity>();
                stateColumn = "publish_status";
            }

            var route = action == "send" ? "api/gameMail/send" : "api/gameMailCampaign/" + action;
            var terminal = action == "revoke" ? 2 : 1;
            if (outcome == "local-failure")
            {
                await _host.Db.Ado.ExecuteCommandAsync($"CREATE FUNCTION mailonce_write_failure() RETURNS trigger AS $$ BEGIN IF NEW.id = {entity.Id} AND NEW.{stateColumn} = {terminal} THEN RAISE EXCEPTION 'simulated local completion failure'; END IF; RETURN NEW; END; $$ LANGUAGE plpgsql");
                await _host.Db.Ado.ExecuteCommandAsync($"CREATE TRIGGER mailonce_write_failure BEFORE UPDATE ON \"{table}\" FOR EACH ROW EXECUTE FUNCTION mailonce_write_failure()");
            }

            try
            {
                var first = _host.Post(route, ApplicationTestHost.Member, _host.A, new { id = entity.Id });
                await remote.Entered.Task.WaitAsync(TimeSpan.FromSeconds(15));
                using (var second = await _host.Post(route, ApplicationTestHost.Member, _host.A, new { id = entity.Id }))
                {
                    Assert.NotEqual(HttpStatusCode.OK, second.StatusCode);
                    Assert.Equal(1, remote.Calls);
                    remote.Release.TrySetResult();
                    using (var completed = await first)
                    {
                        Assert.Equal(outcome == "success", completed.IsSuccessStatusCode);
                        using (var replay = await _host.Post(route, ApplicationTestHost.Member, _host.A, new { id = entity.Id }))
                        {
                            Assert.NotEqual(HttpStatusCode.OK, replay.StatusCode);
                            Assert.Equal(1, remote.Calls);
                            if (action == "send")
                            {
                                var row = await _host.Db.Queryable<GameMailEntity>().InSingleAsync(entity.Id);
                                Assert.Equal(_host.A, row.ApplicationId);
                                Assert.Equal(outcome == "success" ? GameMailStatus.Sent : GameMailStatus.Sending, row.Status);
                                Assert.Equal(outcome == "success" ? 2L : 1L, row.RowVersion);
                                if (outcome != "success")
                                {
                                    using (var execution = new GameFrameX.Core.Service.Application.ApplicationExecutionContext(_host.A, ApplicationTestHost.Member, entity.Id).Enter())
                                    {
                                        await Assert.ThrowsAsync<Exceptions.BusinessException>(() => _host.RunMailJob());
                                        Assert.Equal(1, remote.Calls);
                                        Assert.Equal(GameMailStatus.Sending, (await _host.Db.Queryable<GameMailEntity>().InSingleAsync(entity.Id)).Status);
                                    }
                                }
                            }
                            else
                            {
                                var row = await _host.Db.Queryable<GameMailCampaignEntity>().InSingleAsync(entity.Id);
                                Assert.Equal(_host.A, row.ApplicationId);
                                Assert.Equal(outcome == "success" ? action == "publish" ? MailCampaignPublishStatus.Published : MailCampaignPublishStatus.Revoked
                                    : action == "publish" ? MailCampaignPublishStatus.Publishing : MailCampaignPublishStatus.Revoking, row.PublishStatus);
                                Assert.Equal(1L, row.RowVersion);
                                if (outcome == "success")
                                {
                                    Assert.Equal(777, row.ServerCampaignId);
                                }
                            }
                        }
                    }
                }
            }
            finally
            {
                remote.Release.TrySetResult();
                if (outcome == "local-failure")
                {
                    await _host.Db.Ado.ExecuteCommandAsync($"DROP TRIGGER mailonce_write_failure ON \"{table}\"");
                    await _host.Db.Ado.ExecuteCommandAsync("DROP FUNCTION mailonce_write_failure()");
                }

                await _host.Db.Updateable<GameAreaEntity>().SetColumns(row => row.HttpManageUrl == area.HttpManageUrl)
                    .Where(row => row.Id == area.Id).ExecuteCommandAsync();
            }
        }
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ScheduledAndSynchronousSend_ShareOnePersistentClaim(bool scheduledFirst)
    {
        await ScheduledAndSynchronousSend(scheduledFirst, 0);
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LegacyNullVersion_ScheduledAndSynchronousSend_ShareOnePersistentClaim(bool scheduledFirst)
    {
        await ScheduledAndSynchronousSend(scheduledFirst, null);
    }

    private async Task ScheduledAndSynchronousSend(bool scheduledFirst, long? initialVersion)
    {
        _host.EnsureAvailable();
        await using (var remote = await Remote.Start("success"))
        {
            remote.ReleaseOnSecond = true;
            var area = await _host.Db.Queryable<GameAreaEntity>().InSingleAsync(_host.AreaA);
            await _host.Db.Updateable<GameAreaEntity>().SetColumns(row => row.HttpManageUrl == remote.Url)
                .Where(row => row.Id == area.Id).ExecuteCommandAsync();
            try
            {
                var mail = NewMail(area.Id, initialVersion);
                await InsertWithStoredVersion(mail, initialVersion);

                async Task Job()
                {
                    using (var execution = new GameFrameX.Core.Service.Application.ApplicationExecutionContext(_host.A, ApplicationTestHost.Member, mail.Id).Enter())
                    {
                        await _host.RunMailJob();
                    }
                }

                async Task Sync()
                {
                    using (var response = await _host.Post("api/gameMail/send", ApplicationTestHost.Member, _host.A, new { id = mail.Id }))
                    {
                        Assert.Equal(scheduledFirst ? false : true, response.IsSuccessStatusCode);
                    }
                }

                var first = scheduledFirst ? Job() : Sync();
                await remote.Entered.Task.WaitAsync(TimeSpan.FromSeconds(15));
                if (scheduledFirst)
                {
                    await Sync();
                }
                else
                {
                    await Assert.ThrowsAsync<Exceptions.BusinessException>(Job);
                }

                remote.Release.TrySetResult();
                await first;
                Assert.Equal(1, remote.Calls);
                var row = await _host.Db.Queryable<GameMailEntity>().InSingleAsync(mail.Id);
                Assert.Equal(GameMailStatus.Sent, row.Status);
                Assert.Equal(2L, row.RowVersion);
                await Job();
                using (var replay = await _host.Post("api/gameMail/send", ApplicationTestHost.Member, _host.A, new { id = mail.Id }))
                {
                    Assert.False(replay.IsSuccessStatusCode);
                    Assert.Equal(1, remote.Calls);
                }
            }
            finally
            {
                remote.Release.TrySetResult();
                await _host.Db.Updateable<GameAreaEntity>().SetColumns(row => row.HttpManageUrl == area.HttpManageUrl)
                    .Where(row => row.Id == area.Id).ExecuteCommandAsync();
            }
        }
    }

    [SkippableFact]
    public async Task ApplicationReaderHasNoSendAction_WhileAuthorizedSenderDelivers()
    {
        _host.EnsureAvailable();
        await using (var remote = await Remote.Start("success"))
        {
            remote.Release.TrySetResult();
            var area = await _host.Db.Queryable<GameAreaEntity>().InSingleAsync(_host.AreaB);
            await _host.Db.Updateable<GameAreaEntity>().SetColumns(row => row.HttpManageUrl == remote.Url)
                .Where(row => row.Id == area.Id).ExecuteCommandAsync();
            try
            {
                var mail = new GameMailEntity
                {
                    ApplicationId = _host.B, AreaId = area.Id, IsAllPost = true,
                    Title = "B-mail", SubTitle = "subject", Body = "body", AttachmentsJson = "[]", PlayerIdListJson = "[]", RowVersion = 0
                };
                await _host.Insert(mail);
                using (var reader = await _host.Post("api/gameMail/send", ApplicationTestHost.Member, _host.B, new { id = mail.Id }))
                {
                    Assert.Equal(HttpStatusCode.Forbidden, reader.StatusCode);
                    Assert.Equal(0, remote.Calls);
                    Assert.Equal(GameMailStatus.Draft, (await _host.Db.Queryable<GameMailEntity>().InSingleAsync(mail.Id)).Status);
                    using (var sender = await _host.Post("api/gameMail/send", ApplicationTestHost.OperatorA, _host.B, new { id = mail.Id }))
                    {
                        Assert.Equal(HttpStatusCode.OK, sender.StatusCode);
                        Assert.Equal(1, remote.Calls);
                        Assert.Equal(GameMailStatus.Sent, (await _host.Db.Queryable<GameMailEntity>().InSingleAsync(mail.Id)).Status);
                    }
                }
            }
            finally
            {
                await _host.Db.Updateable<GameAreaEntity>().SetColumns(row => row.HttpManageUrl == area.HttpManageUrl)
                    .Where(row => row.Id == area.Id).ExecuteCommandAsync();
            }
        }
    }

    [SkippableTheory]
    [InlineData(MailCampaignServerCode.NetworkError)]
    [InlineData(MailCampaignServerCode.HasExist)]
    public async Task HistoricalAmbiguousFailure_CannotPublishOrDelete(MailCampaignServerCode code)
    {
        _host.EnsureAvailable();
        var campaign = new GameMailCampaignEntity
        {
            ApplicationId = _host.A, AreaId = _host.AreaA, Name = "historical-unknown",
            TitlesJson = "[]", ContentsJson = "[]", SenderNamesJson = "[]", AttachmentsJson = "[]", ServerIdsJson = "[]", ChannelIdsJson = "[]",
            RowVersion = 0, PublishStatus = MailCampaignPublishStatus.Failed, LastServerCode = code
        };
        await _host.Insert(campaign);
        using (var publish = await _host.Post("api/gameMailCampaign/publish", ApplicationTestHost.Member, _host.A, new { id = campaign.Id }))
        {
            Assert.False(publish.IsSuccessStatusCode);
            using (var delete = await _host.Post("api/gameMailCampaign/delete", ApplicationTestHost.Member, _host.A, new { id = campaign.Id, rowVersion = 0 }))
            {
                Assert.False(delete.IsSuccessStatusCode);
                var row = await _host.Db.Queryable<GameMailCampaignEntity>().InSingleAsync(campaign.Id);
                Assert.Equal(MailCampaignPublishStatus.Failed, row.PublishStatus);
                Assert.Equal(code, row.LastServerCode);
                Assert.Equal(0, row.RowVersion);
                Assert.Equal(false, row.IsDeleted);
            }
        }
    }

    [SkippableFact]
    public async Task ExplicitPublishRejection_CanRetry_AndKeepsServerReceipt()
    {
        _host.EnsureAvailable();
        await using (var remote = await Remote.Start("success"))
        {
            remote.ResponseCode = 2;
            remote.Release.TrySetResult();
            var area = await _host.Db.Queryable<GameAreaEntity>().InSingleAsync(_host.AreaA);
            await _host.Db.Updateable<GameAreaEntity>().SetColumns(row => row.HttpManageUrl == remote.Url)
                .Where(row => row.Id == area.Id).ExecuteCommandAsync();
            try
            {
                var campaign = new GameMailCampaignEntity
                {
                    ApplicationId = _host.A, AreaId = area.Id, Name = "retry-rejected",
                    TitlesJson = "[]", ContentsJson = "[]", SenderNamesJson = "[]", AttachmentsJson = "[]", ServerIdsJson = "[]", ChannelIdsJson = "[]", RowVersion = 0
                };
                await _host.Insert(campaign);
                using (var rejected = await _host.Post("api/gameMailCampaign/publish", ApplicationTestHost.Member, _host.A, new { id = campaign.Id }))
                {
                    Assert.False(rejected.IsSuccessStatusCode);
                    Assert.Equal(MailCampaignPublishStatus.Failed, (await _host.Db.Queryable<GameMailCampaignEntity>().InSingleAsync(campaign.Id)).PublishStatus);
                    remote.ResponseCode = 0;
                    using (var retry = await _host.Post("api/gameMailCampaign/publish", ApplicationTestHost.Member, _host.A, new { id = campaign.Id }))
                    {
                        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
                        var row = await _host.Db.Queryable<GameMailCampaignEntity>().InSingleAsync(campaign.Id);
                        Assert.Equal(MailCampaignPublishStatus.Published, row.PublishStatus);
                        Assert.Equal(777, row.ServerCampaignId);
                        Assert.Equal(1, row.PublishVersion);
                        Assert.Equal(2, remote.Calls);
                    }
                }
            }
            finally
            {
                await _host.Db.Updateable<GameAreaEntity>().SetColumns(row => row.HttpManageUrl == area.HttpManageUrl)
                    .Where(row => row.Id == area.Id).ExecuteCommandAsync();
            }
        }
    }

    [Fact]
    public async Task Postgres_IndependentConnections_CompeteOnSnapshot_AndPreserveUncertainClaim()
    {
        _host.EnsureAvailable();
        var mail = NewMail(_host.AreaA, 0);
        await InsertWithStoredVersion(mail, 0);
        var config = _host.Db.CurrentConnectionConfig;
        Assert.Equal(DbType.PostgreSQL, config.DbType);
        // 宿主已经完成建表。并发连接只认领同一快照，不能各自启动建表事务。
        var winners = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            using (var database = new SqlSugarClient(new ConnectionConfig
                   {
                       ConfigId = "main", DbType = DbType.PostgreSQL, ConnectionString = config.ConnectionString
                   }))
            {
                return await GameMailDeliveryClaim.TryClaimAsync(database, mail);
            }
        }));
        Assert.Single(winners, winner => winner);
        Assert.Equal(GameMailStatus.Sending, (await _host.Db.Queryable<GameMailEntity>().InSingleAsync(mail.Id)).Status);
        Assert.False(await GameMailDeliveryClaim.TryClaimAsync(_host.Db, mail));
        await GameMailDeliveryClaim.CompleteAsync(_host.Db, mail);
        Assert.Equal(GameMailStatus.Sent, (await _host.Db.Queryable<GameMailEntity>().InSingleAsync(mail.Id)).Status);
        Assert.False(await GameMailDeliveryClaim.TryClaimAsync(_host.Db, mail));
    }

    private GameMailEntity NewMail(long areaId, long? version)
    {
        return new GameMailEntity
        {
            ApplicationId = _host.A, AreaId = areaId, CreatedId = ApplicationTestHost.Member,
            IsAllPost = true, Title = "authorized-once", SubTitle = "subject", Body = "body",
            AttachmentsJson = "[]", PlayerIdListJson = "[]", RowVersion = version
        };
    }

    private GameMailCampaignEntity NewCampaign(long areaId, string action, long? version)
    {
        return new GameMailCampaignEntity
        {
            ApplicationId = _host.A, AreaId = areaId, Name = "authorized-once",
            TitlesJson = "[{\"Language\":\"zh-cn\",\"Text\":\"mail\"}]",
            ContentsJson = "[{\"Language\":\"zh-cn\",\"Text\":\"body\"}]",
            SenderNamesJson = "[{\"Language\":\"zh-cn\",\"Text\":\"operations\"}]",
            AttachmentsJson = "[]", ServerIdsJson = "[]", ChannelIdsJson = "[]", RowVersion = version,
            PublishStatus = action == "revoke" ? MailCampaignPublishStatus.Published : MailCampaignPublishStatus.Draft,
            ServerCampaignId = action == "revoke" ? 777 : 0
        };
    }

    private async Task InsertWithStoredVersion<T>(T entity, long? version) where T : EntityBase, new()
    {
        await _host.Insert(entity);
        var table = _host.Db.EntityMaintenance.GetTableName<T>();
        // 用原生 SQL 还原历史 NULL，绕过插入审计和实体默认值，并验证实际存储值。
        if (!version.HasValue)
        {
            Assert.Equal(1, await _host.Db.Ado.ExecuteCommandAsync($"UPDATE \"{table}\" SET row_version = NULL WHERE id = {entity.Id}"));
        }

        Assert.Equal(version.HasValue ? 0 : 1, await _host.Db.Ado.GetIntAsync(
            $"SELECT COUNT(*) FROM \"{table}\" WHERE id = {entity.Id} AND row_version IS NULL"));
        var stored = await _host.Db.Queryable<T>().InSingleAsync(entity.Id);
        Assert.NotNull(stored);
        // NULL 的初始存储由上方 SQL 断言；SqlSugar 物化旧行时可能保留实体默认值零。
        Assert.Equal(version.GetValueOrDefault(), stored.RowVersion.GetValueOrDefault());
    }

    private sealed class Remote : IAsyncDisposable
    {
        private WebApplication _app = null!;
        public string Url => _app.Urls.Single();
        public int Calls;
        public int ResponseCode;
        public bool ReleaseOnSecond;
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public static async Task<Remote> Start(string outcome)
        {
            var remote = new Remote();
            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            remote._app = IsolatedControllerHost<RemoteDispatchTestController>.Build<RequestDelegate>(builder, async (HttpContext context) =>
            {
                await context.Request.ReadFromJsonAsync<global::System.Text.Json.JsonElement>();
                var calls = Interlocked.Increment(ref remote.Calls);
                remote.Entered.TrySetResult();
                if (remote.ReleaseOnSecond && calls == 2)
                {
                    remote.Release.TrySetResult();
                }

                await remote.Release.Task;
                if (outcome == "unknown")
                {
                    context.Abort();
                    return;
                }

                var payload = global::System.Text.Json.JsonSerializer.Serialize(new
                {
                    Code = remote.ResponseCode, CampaignId = 777, Version = 1,
                    PublishedTime = 1800000000, RevokedTime = 1800000001, Message = "local-protocol-result"
                });
                await context.Response.WriteAsJsonAsync(new { code = 0, data = payload });
            });
            await remote._app.StartAsync();
            return remote;
        }

        public async ValueTask DisposeAsync()
        {
            Release.TrySetResult();
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }
}
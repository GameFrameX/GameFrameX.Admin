using GameFrameX.Core.Tests.HttpTesting;
using static GameFrameX.Core.Tests.Online.Console.OnlineAuditSearchTestData;
using System.Net.Http.Json;
using GameFrameX.Application.GmCenter.Console;
using GameFrameX.Application.GmCenter.Console.Dto;
using GameFrameX.Application.ServerCenter.Online;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.Online;
using GameFrameX.Entity.Game.Online;
using GameFrameX.Entity.Log;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using SqlSugar;

namespace GameFrameX.Core.Tests.Online.Console;

public sealed class OnlineAuditSearchServicePostgresTests
{
    [SkippableFact]
    public async Task PostgresSearch_KeysetsCoverSameSecondAndDeepMatches()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var pg, out var reason), reason);
        using (var database = pg!)
        {
            var config = database.BuildDbConfig("main", false);
            SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
            using (var db = new SqlSugarScope(config))
            {
                db.CodeFirst.InitTables(typeof(LogOperationEntity), typeof(GamePenaltyEntity), typeof(GameOnlineConfigRolloutEntity),
                    typeof(GameAreaEntity), typeof(GameOnlinePlayerSegmentEntity), typeof(SystemLogOperationEntity));
                const long app = ReadServiceTestAuthorization.ApplicationId;
                const string route = "api/onlineAuditSearch/page";
                using (var authorization = new ReadServiceTestAuthorization(db, route, "api/gameMail/page", "api/gamePenalty/page"))
                {
                    authorization.Enter(route);
                    var service = new OnlineAuditSearchService(new SqlSugarRepository<SystemLogOperationEntity>(db), new SqlSugarRepository<GamePenaltyEntity>(db), new SqlSugarRepository<GameOnlineConfigRolloutEntity>(db), BuildOnlineEventFake(), new OnlineScopeContextFactory(new SqlSugarRepository<GameAreaEntity>(db)));
                    for (var i = 1; i <= 75; i++)
                    {
                        ReadServiceTestAuthorization.Insert(db, new LogOperationEntity
                        {
                            Id = i, ApplicationId = app, EventScope = "Application", SourceModule = "gameMail",
                            Account = i == 74 ? "deep-match" : "batch", IsDeleted = false, LogDateTime = T4, CreatedTime = T4
                        });
                    }

                    ReadServiceTestAuthorization.Insert(db, new LogOperationEntity
                    {
                        Id = 76, ApplicationId = app, EventScope = "Application",
                        SourceModule = "gamePlayerOrder", LogDateTime = T4, CreatedTime = T4, Account = "deep-match"
                    });
                    ReadServiceTestAuthorization.Insert(db, new LogOperationEntity
                    {
                        Id = 77, ApplicationId = app + 1, EventScope = "Application",
                        SourceModule = "gameMail", LogDateTime = T4, CreatedTime = T4, Account = "deep-match"
                    });
                    for (var i = 1; i <= 3; i++)
                    {
                        ReadServiceTestAuthorization.Insert(db, new GamePenaltyEntity { Id = i, ApplicationId = app, OperatorId = i, CreatedTime = T4, TargetId = "synthetic" });
                    }

                    async Task Check(string? actor, IEnumerable<string> expected)
                    {
                        var seen = new List<string>();
                        var cursors = new HashSet<string>();
                        string? cursor = null;
                        do
                        {
                            var page = await service.PageAsync(new PageOnlineAuditSearchRequest { Cursor = cursor, PageSize = 7, Operator = actor });
                            seen.AddRange(page.Items.Select(row => row.SortKey));
                            Assert.Equal(page.HasMore, page.NextCursor != null);
                            if (page.HasMore)
                            {
                                Assert.Equal(7, page.Items.Count);
                                Assert.True(cursors.Add(page.NextCursor!));
                            }

                            cursor = page.NextCursor;
                        } while (cursor != null);

                        Assert.Equal(expected, seen);
                    }

                    string Key(string source, int id)
                    {
                        return source + id.ToString("D20");
                    }

                    await Check("batch", Enumerable.Range(1, 75).Where(id => id != 74).Select(id => Key("A", id)));
                    await Check(null, Enumerable.Range(1, 75).Select(id => Key("A", id)).Concat(Enumerable.Range(1, 3).Select(id => Key("C", id))));
                    await Check("deep-match", new[] { Key("A", 74) });
                }
            }
        }
    }

    [SkippableFact]
    public async Task PostgresSearch_OrderedHttpPagesPreserveTiesAndSparseMatches()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var pg, out var reason), reason);
        using (var database = pg!)
        {
            var config = database.BuildDbConfig("main", false);
            SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
            using (var db = new SqlSugarScope(config))
            {
                db.CodeFirst.InitTables(typeof(LogOperationEntity), typeof(GamePenaltyEntity), typeof(GameOnlineConfigRolloutEntity),
                    typeof(GameAreaEntity), typeof(GameOnlinePlayerSegmentEntity), typeof(SystemLogOperationEntity));
                const string route = "api/onlineAuditSearch/page";
                using (var authorization = new ReadServiceTestAuthorization(db, route))
                {
                    authorization.Enter(route);
                    ReadServiceTestAuthorization.Insert(db, new GameAreaEntity { Id = 1001, ApplicationId = ReadServiceTestAuthorization.ApplicationId, IsEnabled = true });
                    var builder = WebApplication.CreateBuilder();
                    builder.WebHost.UseUrls("http://127.0.0.1:0");
                    var calls = 0;
                    var events = Enumerable.Range(0, 30).Select(i => new OnlineAuditEventEntryResponse
                    {
                        EventId = "item-" + i.ToString("D2"), OccurredAt = T4 - i / 2, OperatorId = i == 29 ? "needle" : "actor"
                    }).ToList();
                    await using (var server = IsolatedControllerHost<OnlineAuditQueryTestController>.Build<Func<OnlineAuditEventQueryRequest, IResult>>(builder, (OnlineAuditEventQueryRequest request) =>
                                 {
                                     Interlocked.Increment(ref calls);
                                     var offset = request.Cursor == null ? 0 : int.Parse(request.Cursor);
                                     var window = events.Where(row => request.EndTime == null || row.OccurredAt <= request.EndTime).ToList();
                                     var items = window.Skip(offset).Take(3).ToList();
                                     var more = offset + items.Count < window.Count;
                                     return Results.Json(new { Items = items, HasMore = more, NextCursor = more ? (offset + items.Count).ToString() : null, DescendingTime = true });
                                 }))
                    {
                        await server.StartAsync();
                        using (var http = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri(server.Urls.Single()) })
                        {
                            var service = new OnlineAuditSearchService(new SqlSugarRepository<SystemLogOperationEntity>(db), new SqlSugarRepository<GamePenaltyEntity>(db), new SqlSugarRepository<GameOnlineConfigRolloutEntity>(db), new AuditHttpClient(http), new OnlineScopeContextFactory(new SqlSugarRepository<GameAreaEntity>(db)));
                            var read = new List<string>();
                            var pageCalls = new List<int>();
                            string? cursor = null;
                            do
                            {
                                var before = calls;
                                var page = await service.PageAsync(new PageOnlineAuditSearchRequest { ServerId = 1001, Cursor = cursor, PageSize = 2 });
                                read.AddRange(page.Items.Select(item => item.SortKey));
                                pageCalls.Add(calls - before);
                                cursor = page.NextCursor;
                                Assert.Equal(page.HasMore, cursor != null);
                            } while (cursor != null);

                            Assert.Equal(events.Select(item => "B" + item.EventId), read);
                            var sparseStart = calls;
                            var sparse = await service.PageAsync(new PageOnlineAuditSearchRequest { ServerId = 1001, Operator = "needle", PageSize = 2 });
                            Assert.Equal("Bitem-29", Assert.Single(sparse.Items).SortKey);
                            Assert.False(sparse.HasMore);
                            Assert.Equal(10, calls - sparseStart);
                            Assert.Equal(2, pageCalls[0]);
                            // 第二页从游标秒重读，同秒尾部须继续取样直到严格越过候选窗口。
                            Assert.Equal(3, pageCalls[1]);
                        }
                    }
                }
            }
        }
    }

    private sealed class AuditHttpClient : IOnlineServerClient
    {
        private readonly HttpClient _http;

        public AuditHttpClient(HttpClient http)
        {
            _http = http;
        }

        public async Task<T> PostAsync<T>(string action, object request, OnlineScopeContext scope) where T : class
        {
            using (var result = await _http.PostAsJsonAsync(action, request))
            {
                result.EnsureSuccessStatusCode();
                return (await result.Content.ReadFromJsonAsync<T>())!;
            }
        }

        public Task<T> GetAsync<T>(string action, OnlineScopeContext scope) where T : class
        {
            throw new NotSupportedException();
        }
    }
}
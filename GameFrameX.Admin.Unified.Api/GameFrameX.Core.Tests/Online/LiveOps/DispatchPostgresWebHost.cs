using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business.Device;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.Announcement;
using GameFrameX.Entity.Business.Game.RemoteConfig;
using GameFrameX.Entity.Game.Mail;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.Business;
using SqlSugar;

namespace GameFrameX.Core.Tests.Online.LiveOps;

/// <summary>在独占 PostgreSQL 库上启动正式 Web 进程，经登录端点取得普通成员会话。只向回环地址发送 HTTP。</summary>
public sealed class DispatchPostgresWebHost : IAsyncLifetime
{
    private PostgresTestDatabase? _database;
    private Process? _web;
    private DirectoryInfo? _work;
    private string _unavailable = string.Empty;
    private SqlSugarClient _db = null!;
    private HttpClient _root = null!;
    internal HttpClient Member { get; private set; } = null!;
    internal long ApplicationA { get; private set; }
    internal long ApplicationB { get; private set; }
    private long _role;
    private long _button;

    public async Task InitializeAsync()
    {
        if (!PostgresTestDatabase.TryCreate(out _database, out _unavailable, "gfx_dispatch"))
        {
            return;
        }

        var config = _database!.BuildDbConfig("main", false);
        config.MoreSettings.IsAutoRemoveDataCache = false;
        _db = new SqlSugarClient(config);
        var major = Convert.ToInt32(await _db.Ado.GetScalarAsync("SHOW server_version_num")) / 10000;
        Assert.Equal(16, major);
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(20)) + "Aa1!";
        _work = Directory.CreateTempSubdirectory("gfx-dispatch-");
        // 使用当前构建配置的 Web 输出及其配置文件，隔离宿主日志和运行时数据。
        var testsBin = new DirectoryInfo(AppContext.BaseDirectory);
        var webBin = Path.Combine(testsBin.Parent!.Parent!.Parent!.Parent!.FullName, "GameFrameX.Web.Api", "bin",
            testsBin.Parent.Name, testsBin.Name);
        foreach (var file in Directory.EnumerateFiles(webBin, "*.dll").Concat(Directory.EnumerateFiles(webBin, "*.json")))
        {
            File.Copy(file, Path.Combine(_work.FullName, Path.GetFileName(file)));
        }

        var configuration = _work.CreateSubdirectory("Configuration");
        foreach (var file in Directory.EnumerateFiles(Path.Combine(webBin, "Configuration"), "*.json"))
        {
            File.Copy(file, Path.Combine(configuration.FullName, Path.GetFileName(file)));
        }

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var address = new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}");
        listener.Stop();
        var start = new ProcessStartInfo("dotnet", "GameFrameX.Web.Api.dll")
        {
            WorkingDirectory = _work.FullName, UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true
        };
        start.Environment["DBTYPE"] = "PostgreSQL";
        start.Environment["CONNECTIONSTRING"] = _database.ConnectionString;
        start.Environment["ASPNETCORE_URLS"] = address.ToString();
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        start.Environment["GFX_SUPERADMIN_INITIAL_PASSWORD"] = password;
        start.Environment["GAMEFRAMEX_ADMIN_INITIAL_ACCOUNT"] = "fixture_admin";
        start.Environment["GAMEFRAMEX_ADMIN_INITIAL_PASSWORD"] = password;
        start.Environment["JWTSettings__IssuerSigningKey"] = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        start.Environment["GFX_DISABLE_SCHEDULE"] = "1";
        start.Environment["OTEL_SDK_DISABLED"] = "true";
        start.Environment["IsGrafanaLoki"] = "false";
        _web = Process.Start(start)!;
        _web.BeginOutputReadLine();
        _web.BeginErrorReadLine();
        _root = new HttpClient { BaseAddress = address };
        using (var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2)))
        {
            while (true)
            {
                Assert.False(_web.HasExited, "正式 Web 在就绪前退出");
                try
                {
                    using (var ready = await _root.GetAsync("/health", timeout.Token))
                    {
                        if (ready.IsSuccessStatusCode)
                        {
                            break;
                        }
                    }
                }
                catch (HttpRequestException)
                {
                }

                await Task.Delay(200, timeout.Token);
            }

            await LoginAsync(_root, "superadmin", password);
            ApplicationA = await AddApplicationAsync("WIRE_A");
            ApplicationB = await AddApplicationAsync("WIRE_B");
            _button = (await _db.Queryable<GlobalMenuEntity>().SingleAsync(row => row.Key == "onlineLiveOpsDispatch:dispatch")).Id;
            const string role = "wire_dispatch";
            await SuccessAsync(_root, "role/add", new { name = role, code = role, usage = 1, isEnabled = true, menuIdList = new[] { _button } });
            _role = (await _db.Queryable<RoleEntity>().SingleAsync(row => row.Code == role)).Id;
            const string account = "wire_member";
            await SuccessAsync(_root, "user/add", new { account, realName = account, accountType = 888, roleIdList = Array.Empty<long>() });
            var user = (await _db.Queryable<UserEntity>().SingleAsync(row => row.Account == account)).Id;
            var credentials = await SuccessAsync(_root, "user/resetPwd", new { id = user });
            await SuccessAsync(_root, "applicationMember/grant", new { applicationId = ApplicationA, userId = user, roleIds = new[] { _role } }, ApplicationA);
            Member = new HttpClient { BaseAddress = address };
            await LoginAsync(Member, account, Property(credentials, "NewPassword").GetString()!);
        }
    }

    internal async Task<HttpResponseMessage> AddConfigAsync(Dictionary<string, object> fields)
    {
        using (var request = new HttpRequestMessage(HttpMethod.Post, "/api/GameAppRemoteConfig/Add"))
        {
            request.Headers.Add("X-Application-Id", ApplicationA.ToString());
            request.Content = JsonContent.Create(fields);
            return await _root.SendAsync(request);
        }
    }

    internal Task<JsonElement> PublishMailAsync(long id)
    {
        return SuccessAsync(_root, "gameMailCampaign/publish", new { id }, ApplicationA);
    }

    internal void RequirePostgres()
    {
        Skip.If(_unavailable.Length > 0, _unavailable);
    }

    internal Task SetGrantAsync(bool grant)
    {
        return SuccessAsync(_root, "role/grantMenu", new { id = _role, menuIdList = grant ? new[] { _button } : Array.Empty<long>() });
    }

    private async Task<long> AddApplicationAsync(string code)
    {
        return long.Parse(Property(await SuccessAsync(_root, "application/add", new { name = code, code }), "Id").ToString());
    }

    internal static JsonElement Property(JsonElement value, string name)
    {
        return value.EnumerateObject().Single(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;
    }

    private static async Task LoginAsync(HttpClient client, string account, string password)
    {
        var credentials = await SuccessAsync(client, "systemAuth/login", new { account, password });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Property(credentials, "AccessToken").GetString());
    }

    private static async Task<JsonElement> SuccessAsync(HttpClient client, string route, object body, long? application = null)
    {
        using (var request = new HttpRequestMessage(HttpMethod.Post, "/api/" + route) { Content = JsonContent.Create(body) })
        {
            if (application.HasValue)
            {
                request.Headers.Add("X-Application-Id", application.Value.ToString());
            }

            using (var response = await client.SendAsync(request))
            {
                var result = await response.Content.ReadFromJsonAsync<JsonElement>();
                Assert.True(response.IsSuccessStatusCode && result.GetProperty("code").GetInt32() == 0,
                    $"{route} HTTP {(int)response.StatusCode}, code {result.GetProperty("code")}");
                return result.TryGetProperty("data", out var data) ? data : default;
            }
        }
    }

    internal async Task SeedAsync(int source, long application, long key, long server, string url)
    {
        await InsertAsync(new GameAreaEntity { Id = server, ApplicationId = application, IsDeleted = false, IsEnabled = true, HttpManageUrl = url, OnlineAdminApiPrefix = "online/admin" });
        switch (source)
        {
            case 1: await InsertAsync(new GameAppRemoteConfigEntity { Id = key, ApplicationId = application, IsDeleted = false, IsEnabled = true }); break;
            case 2: await InsertAsync(new GameAppDeviceGroupEntity { Id = key, ApplicationId = application, IsDeleted = false, IsEnabled = true }); break;
            case 3: await InsertAsync(new GameTimeJobEntity { Id = key, ApplicationId = application, IsDeleted = false, IsEnabled = true }); break;
            case 4: await InsertAsync(new GameAnnouncementEntity { Id = key, ApplicationId = application, IsDeleted = false, IsEnabled = true }); break;
            case 5:
                await SeedMailAsync(application, key, server, MailCampaignPublishStatus.Draft);
                break;
        }
    }

    internal Task SeedMailAsync(long application, long key, long server, MailCampaignPublishStatus status)
    {
        return InsertAsync(new GameMailCampaignEntity
        {
            Id = key, ApplicationId = application, AreaId = server, IsDeleted = false, IsEnabled = true, PublishStatus = status,
            TitlesJson = "[]", ContentsJson = "[]", SenderNamesJson = "[]", AttachmentsJson = "[]", ServerIdsJson = "[]", ChannelIdsJson = "[]"
        });
    }

    private async Task InsertAsync<T>(T entity) where T : class, new()
    {
        foreach (var field in typeof(T).GetProperties().Where(field => field.CanWrite && field.PropertyType == typeof(string) && field.GetValue(entity) == null))
        {
            field.SetValue(entity, string.Empty);
        }

        await _db.Insertable(entity).ExecuteCommandAsync();
    }

    public async Task DisposeAsync()
    {
        Member?.Dispose();
        _root?.Dispose();
        try
        {
            if (_web != null && !_web.HasExited)
            {
                _web.Kill(true);
                await _web.WaitForExitAsync();
            }
        }
        finally
        {
            _web?.Dispose();
            _db?.Dispose();
            _database?.Dispose();
            _work?.Delete(true);
        }
    }
}
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Npgsql;
using static GameFrameX.Core.Tests.Authorization.Evidence.AuthorizationEvidenceEnvironment;

namespace GameFrameX.Core.Tests.Authorization.Evidence;

/// <summary>
/// 一次具体请求的固定定义。期望结果不写在这里：期望来自旧版实际结果，候选逐行对齐。
/// </summary>
public sealed record EvidenceCase(string CaseId, string Matrix, EvidenceIdentity Identity, string Method, string Route, string? Application, string BodyKind, string Note)
{
    public string Key => CaseId + "|" + Identity + "|" + Method + " " + Route + "|" + (Application ?? "-") + "|" + BodyKind;
}

/// <summary>
/// 冻结的用例表：每个 case_id 对应一次具体请求，覆盖本人与平台例外、应用读写、页面与动作分离、固定拒绝与跨应用不可见。
/// </summary>
public static class AuthorizationEvidenceCases
{
    public const string ApplicationA = "C418_A";

    public const string ApplicationB = "C418_B";

    public const string ReaderRole = "C418_READER_A";

    public const string DetailRole = "C418_DETAIL_A";

    public const string PublisherRole = "C418_PUBLISH_B";

    public const string PlatformRole = "C418_PLAT";

    public static readonly IReadOnlyList<EvidenceCase> All = new[]
    {
        new EvidenceCase("C01", "A02a", EvidenceIdentity.FirstInstallAdministrator, "GET", "api/gameorder/detail", ApplicationA, "OrderDetail", "应用管理员读取订单详情"),
        new EvidenceCase("C02", "A02a/A07", EvidenceIdentity.ApplicationReaderA, "GET", "api/gameorder/detail", ApplicationA, "OrderDetail", "仅页面授权不授予详情"),
        new EvidenceCase("C03", "A02a/A07", EvidenceIdentity.ApplicationDetailA, "GET", "api/gameorder/detail", ApplicationA, "OrderDetail", "显式详情动作放行"),
        new EvidenceCase("C04", "A06", EvidenceIdentity.ApplicationDetailA, "GET", "api/gameorder/detail", ApplicationB, "OrderDetail", "非成员应用与不存在一致"),
        new EvidenceCase("C05", "A06", EvidenceIdentity.ApplicationDetailA, "GET", "api/gameorder/detail", null, "OrderDetail", "缺目标应用"),
        new EvidenceCase("C06", "A06", EvidenceIdentity.SuperAdministrator, "GET", "api/gameorder/detail", ApplicationB, "OrderDetail", "超管在未授权应用与不存在一致"),
        new EvidenceCase("C07", "A06", EvidenceIdentity.ZeroGrant, "GET", "api/gameorder/detail", ApplicationA, "OrderDetail", "零授权账号"),
        new EvidenceCase("C08", "A02a/A07", EvidenceIdentity.ApplicationReaderA, "POST", "api/gameorder/page", ApplicationA, "Page", "页面动作放行"),
        new EvidenceCase("C09", "A07", EvidenceIdentity.ApplicationReaderA, "POST", "api/gamemailtemplatecategory/select", ApplicationA, "Select", "页面权限不向下授予选择器"),
        new EvidenceCase("C10", "A07", EvidenceIdentity.ApplicationReaderA, "POST", "api/gamemailtemplatecategory/selectString", ApplicationA, "Select", "页面权限不向下授予字符串选择器"),
        new EvidenceCase("C11", "A02a/A07", EvidenceIdentity.ApplicationDetailA, "GET", "api/gamemail/detail", ApplicationA, "MailDetail", "邮件详情动作放行"),
        new EvidenceCase("C12", "A07", EvidenceIdentity.ApplicationReaderA, "GET", "api/gamemail/detail", ApplicationA, "MailDetail", "仅页面不授予邮件详情"),
        new EvidenceCase("C13", "A02a", EvidenceIdentity.ApplicationReaderA, "GET", "api/gamemailcampaign/detail", ApplicationA, "MailCampaignDetail", "仅页面不授予活动详情"),
        new EvidenceCase("C14", "A02a", EvidenceIdentity.ApplicationDetailA, "GET", "api/gamemailcampaign/detail", ApplicationA, "MailCampaignDetail", "详情角色缺活动动作"),
        new EvidenceCase("C15", "A02a", EvidenceIdentity.FirstInstallAdministrator, "GET", "api/gamemailcampaign/detail", ApplicationA, "MailCampaignDetail", "应用管理员读取活动详情"),
        new EvidenceCase("C16", "A02a", EvidenceIdentity.FirstInstallAdministrator, "GET", "api/gameorderfulfillment/detail", ApplicationA, "FulfillmentDetail", "应用管理员读取履约详情"),
        new EvidenceCase("C17", "A02a", EvidenceIdentity.ApplicationReaderA, "GET", "api/gameorderfulfillment/detail", ApplicationA, "FulfillmentDetail", "仅页面不授予履约详情"),
        new EvidenceCase("C18", "A04", EvidenceIdentity.PlatformOperator, "POST", "api/role/page", null, "Page", "平台角色访问平台管理"),
        new EvidenceCase("C19", "A04", EvidenceIdentity.ApplicationReaderA, "POST", "api/role/page", null, "Page", "应用成员不获得平台管理"),
        new EvidenceCase("C20", "A04", EvidenceIdentity.ZeroGrant, "GET", "api/user/baseinfo", null, "None", "本人信息仅登录"),
        new EvidenceCase("C21", "A04", EvidenceIdentity.ZeroGrant, "POST", "api/user/page", null, "Page", "账号管理按平台类默认"),
        new EvidenceCase("C22", "A04", EvidenceIdentity.SuperAdministrator, "POST", "api/user/page", null, "Page", "超管访问账号管理"),
        new EvidenceCase("C23", "A04", EvidenceIdentity.Anonymous, "POST", "api/user/page", null, "Page", "匿名拒绝"),
        new EvidenceCase("C24", "A04", EvidenceIdentity.Anonymous, "GET", "api/globaldictionarydata/datalist", null, "None", "公开字典读"),
        new EvidenceCase("C25", "A06", EvidenceIdentity.ApplicationPublisherB, "POST", "api/gamemail/page", ApplicationB, "Page", "B 发布角色读取 B 邮件"),
        new EvidenceCase("C26", "A06", EvidenceIdentity.ApplicationPublisherB, "POST", "api/gamemail/page", ApplicationA, "Page", "B 发布角色对 A 不可见"),
        new EvidenceCase("C27", "A07", EvidenceIdentity.ApplicationReaderA, "POST", "api/gamearea/select", ApplicationA, "Select", "显式种子选择器未授予"),
        new EvidenceCase("C28", "A04", EvidenceIdentity.ApplicationReaderA, "GET", "api/user/baseinfo", ApplicationA, "None", "方法例外不因应用头改变"),
        new EvidenceCase("C29", "A10", EvidenceIdentity.FirstInstallAdministrator, "POST", "api/gameorder/add", ApplicationA, "OrderAdd", "固定拒绝动作对应用管理员同样拒绝"),
        new EvidenceCase("C30", "A10", EvidenceIdentity.SuperAdministrator, "POST", "api/gameorder/add", ApplicationA, "OrderAdd", "固定拒绝动作对超管同样拒绝"),
        new EvidenceCase("C31", "A07", EvidenceIdentity.ApplicationDetailA, "POST", "api/gamemailtemplatecategory/select", ApplicationA, "Select", "显式授予的选择器动作放行"),
        new EvidenceCase("C36", "A07", EvidenceIdentity.ApplicationDetailA, "POST", "api/gamemailtemplatecategory/selectString", ApplicationA, "Select", "显式选择器动作不授予字符串选择器"),
        new EvidenceCase("C37", "A07", EvidenceIdentity.ApplicationReaderA, "POST", "api/gamemailtemplatecategory/page", ApplicationA, "Page", "页面动作放行"),
        new EvidenceCase("C38", "A15", EvidenceIdentity.ApplicationReaderA, "POST", "api/gamegoods/selectString", ApplicationA, "Select", "自动绑定软删后恢复，未授予仍拒绝"),
        new EvidenceCase("C39", "A15", EvidenceIdentity.ApplicationDetailA, "POST", "api/gamegoods/select", ApplicationA, "Select", "停用的自动按钮即使被角色持有也不授权"),
        new EvidenceCase("C40", "A10", EvidenceIdentity.ApplicationDetailA, "POST", "api/c418legacy/removed", ApplicationA, "Page", "孤儿端点按不存在处理"),
        new EvidenceCase("C41", "A15", EvidenceIdentity.SuperAdministrator, "POST", "api/gamedockertag/select", ApplicationB, "Select", "平台选择器对超管按平台角色判定"),
        new EvidenceCase("C42", "A15", EvidenceIdentity.PlatformOperator, "POST", "api/gamedockertag/select", null, "Select", "平台选择器对无平台角色拒绝"),
        new EvidenceCase("C43", "A15", EvidenceIdentity.SuperAdministrator, "POST", "api/globallanguage/select", null, "Select", "平台服务选择器超管放行"),
        new EvidenceCase("C44", "A15", EvidenceIdentity.ApplicationReaderA, "POST", "api/globallanguage/select", ApplicationA, "Select", "应用成员不因应用头获得平台选择器"),
        new EvidenceCase("C32", "A07", EvidenceIdentity.ApplicationReaderA, "GET", "api/gameorder/detail", ApplicationA, "MissingOrderDetail", "有动作但记录不存在"),
        new EvidenceCase("C33", "A09a", EvidenceIdentity.ApplicationDetailA, "GET", "api/gamemailcampaign/detail", ApplicationB, "MailCampaignDetail", "跨应用活动详情与不存在一致"),
        new EvidenceCase("C34", "A02a", EvidenceIdentity.SuperAdministrator, "GET", "api/gameorder/detail", ApplicationA, "OrderDetail", "超管持只读模板后读取订单详情"),
        new EvidenceCase("C35", "A02a", EvidenceIdentity.SuperAdministrator, "GET", "api/gamemail/detail", ApplicationA, "MailDetail", "超管持只读模板缺邮件详情动作"),
    };

    /// <summary>
    /// 用例表按行写出，运行前冻结。
    /// </summary>
    public static void WriteCases(string path)
    {
        var rows = new List<IEnumerable<object?>> { new object[] { "case_id", "matrix", "identity", "http_method", "route", "application", "body_kind", "note" } };
        foreach (var item in All)
        {
            rows.Add(new object[] { item.CaseId, item.Matrix, item.Identity, item.Method, item.Route, item.Application, item.BodyKind, item.Note });
        }

        WriteTsv(path, rows);
    }
}

/// <summary>
/// 合成身份的持久化：标识保存在证据目录的 identities.tsv，口令保存在证据目录之外的秘密文件，二者分离。
/// </summary>
internal sealed class EvidenceIdentityStore
{
    private static readonly Regex AccountPattern = new("^[a-z0-9_]+$", RegexOptions.Compiled);

    private Dictionary<string, JsonElement> _accounts = new(StringComparer.Ordinal);

    public string SecretsPath { get; private set; } = string.Empty;

    public bool Loaded { get; private set; }

    public static EvidenceIdentityStore Load()
    {
        var store = new EvidenceIdentityStore { SecretsPath = Require("GFX_C418_EVIDENCE_SECRETS") };
        if (File.Exists(store.SecretsPath))
        {
            store._accounts = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllText(store.SecretsPath))!;
            store.Loaded = true;
        }

        return store;
    }

    public bool Has(EvidenceIdentity identity) => identity == EvidenceIdentity.Anonymous || identity == EvidenceIdentity.SuperAdministrator || identity == EvidenceIdentity.FirstInstallAdministrator || _accounts.ContainsKey(AccountOf(identity));

    public string AccountOf(EvidenceIdentity identity) => identity switch
    {
        EvidenceIdentity.SuperAdministrator => "superadmin",
        EvidenceIdentity.FirstInstallAdministrator => "c418_admin",
        EvidenceIdentity.PlatformOperator => "c418_platform",
        EvidenceIdentity.ApplicationReaderA => "c418_reader_a",
        EvidenceIdentity.ApplicationDetailA => "c418_detail_a",
        EvidenceIdentity.ApplicationPublisherB => "c418_publish_b",
        EvidenceIdentity.ZeroGrant => "c418_zero",
        _ => string.Empty,
    };

    public string? IdOf(EvidenceIdentity identity) => _accounts.TryGetValue(AccountOf(identity), out var value) && value.TryGetProperty("id", out var id) ? id.ToString() : null;

    public string? PasswordOf(EvidenceIdentity identity) => identity switch
    {
        EvidenceIdentity.SuperAdministrator => Environment.GetEnvironmentVariable(SuperAdministratorPasswordVariable),
        EvidenceIdentity.FirstInstallAdministrator => Environment.GetEnvironmentVariable(PasswordVariable),
        _ => _accounts.TryGetValue(AccountOf(identity), out var value) && value.TryGetProperty("password", out var password) ? password.GetString() : null,
    };

    public string? ApplicationId(string code) => _accounts.TryGetValue("application:" + code, out var value) ? value.GetProperty("id").ToString() : null;

    public string? BusinessId(string name) => _accounts.TryGetValue("business:" + name, out var value) ? value.GetProperty("id").ToString() : null;

    public void Save(string account, long id, string? password)
    {
        if (!AccountPattern.IsMatch(account))
        {
            throw new InvalidOperationException("账号名不合法：" + account);
        }

        _accounts[account] = JsonSerializer.SerializeToElement(new { id, password });
        Persist();
    }

    public void SaveNamed(string key, long id)
    {
        _accounts[key] = JsonSerializer.SerializeToElement(new { id });
        Persist();
    }

    private void Persist()
    {
        var directory = Path.GetDirectoryName(SecretsPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(SecretsPath, JsonSerializer.Serialize(_accounts));
        Loaded = true;
    }
}

/// <summary>
/// 正式宿主的 HTTP 会话：真实表单登录、真实 Bearer 令牌与目标应用请求头。令牌只在内存中使用，不落盘。
/// </summary>
internal sealed class EvidenceHostClient : IDisposable
{
    private readonly HttpClient _client;

    private EvidenceHostClient(HttpClient client)
    {
        _client = client;
    }

    public static EvidenceHostClient Create()
    {
        var handler = new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false };
        return new EvidenceHostClient(new HttpClient(handler, disposeHandler: true) { BaseAddress = new Uri(Require(HostVariable)), Timeout = TimeSpan.FromSeconds(60) });
    }

    /// <summary>以真实登录端点换取访问令牌；登录失败视为环境问题直接失败。</summary>
    public async Task<string> LoginAsync(string account, string password)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/systemAuth/login") { Content = JsonContent.Create(new { account, password }) };
        using var response = await _client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException("登录失败：" + account + " HTTP " + (int)response.StatusCode + " " + body);
        }

        using var document = JsonDocument.Parse(body);
        var data = document.RootElement.GetProperty("data");
        foreach (var property in data.EnumerateObject())
        {
            if (property.Name.Equals("accessToken", StringComparison.OrdinalIgnoreCase))
            {
                return property.Value.GetString()!;
            }
        }

        throw new InvalidOperationException("登录响应缺少访问令牌：" + account);
    }

    public async Task<EvidenceResponse> SendAsync(string? token, string method, string route, object? body, string? application)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), "/" + route);
        if (token != null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (!string.IsNullOrEmpty(application))
        {
            request.Headers.Add("X-Application-Id", application);
        }

        request.Content = JsonContent.Create(body ?? new { });
        using var response = await _client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return new EvidenceResponse((int)response.StatusCode, text);
    }

    public void Dispose()
    {
        _client.Dispose();
    }

    internal sealed record EvidenceResponse(int Status, string Body)
    {
        public string Code
        {
            get
            {
                if (!Body.StartsWith('{')) return string.Empty;
                using var document = JsonDocument.Parse(Body);
                return document.RootElement.TryGetProperty("code", out var code) ? code.ToString() : string.Empty;
            }
        }

        public string Message
        {
            get
            {
                if (!Body.StartsWith('{')) return string.Empty;
                using var document = JsonDocument.Parse(Body);
                return document.RootElement.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String ? message.GetString()! : string.Empty;
            }
        }

        public string DataDigest
        {
            get
            {
                if (!Body.StartsWith('{')) return "non-json";
                using var document = JsonDocument.Parse(Body);
                if (!document.RootElement.TryGetProperty("data", out var data) || data.ValueKind == JsonValueKind.Null) return "null";
                // 只保留形状与标识类字段，避免把业务内容写入证据。
                return data.ValueKind switch
                {
                    JsonValueKind.Object => string.Join(",", data.EnumerateObject().Select(p => p.Name + ":" + Shape(p.Value))),
                    JsonValueKind.Array => "array#" + data.GetArrayLength(),
                    _ => data.ValueKind.ToString(),
                };
            }
        }

        private static string Shape(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.Object => "object",
            JsonValueKind.Array => "array#" + value.GetArrayLength(),
            JsonValueKind.Number => "number",
            JsonValueKind.String => "string",
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => "null",
        };
    }
}

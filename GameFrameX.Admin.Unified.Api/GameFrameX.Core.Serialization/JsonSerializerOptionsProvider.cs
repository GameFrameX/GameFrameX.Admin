using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using GameFrameX.Foundation.Json;
using GameFrameX.Foundation.Http.Normalization;

namespace GameFrameX.Core.Serialization;

/// <summary>
/// 管理后台、游戏接口和外部协议的共享 JSON 配置。
/// </summary>
public static class JsonSerializerOptionsProvider
{
    /// <summary>中间件与 MVC 共用相同信封字段，保留中间件原有的默认转义规则。</summary>
    public static readonly JsonSerializerOptions Envelope = MakeReadOnly(new JsonSerializerOptions { TypeInfoResolver = CreateTypeInfoResolver(false) });

    /// <summary>腾讯云 SES 使用严格下划线命名，保留 null 和数字枚举。</summary>
    public static readonly JsonSerializerOptions PlainSnakeCaseLower = MakeReadOnly(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    });

    /// <summary>Xsolla 交易查询使用下划线命名，并接受大小写不同的响应字段。</summary>
    public static readonly JsonSerializerOptions PlainSnakeCaseLowerCaseInsensitive = MakeReadOnly(new JsonSerializerOptions(PlainSnakeCaseLower)
    {
        PropertyNameCaseInsensitive = true,
    });

    /// <summary>Apple JWS 头只匹配小驼峰字段，不启用 Web 或 Foundation 的宽松读取。</summary>
    public static readonly JsonSerializerOptions PlainCamelCase = MakeReadOnly(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    });

    /// <summary>登录凭证拒绝未知字段和重复键，限制嵌套深度。</summary>
    public static readonly JsonSerializerOptions LoginCredential = MakeReadOnly(new JsonSerializerOptions
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 8,
    });

    /// <summary>管理端手动序列化与 MVC、SignalR 共用 Configure 规则。</summary>
    public static readonly JsonSerializerOptions Admin = CreateAdmin();

    /// <summary>
    /// 裸默认（按声明名写出、读大小写敏感、null 照写、枚举数字、默认编码器）加读大小写不敏感。
    /// <para>用于把 PascalCase 属性的配置对象按任意大小写的键名读回：支付渠道 ConfigJson、迁移归类文件等。</para>
    /// </summary>
    public static readonly JsonSerializerOptions PlainCaseInsensitive = MakeReadOnly(new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
    });

    /// <summary>
    /// Foundation 默认的拷贝加 snake_case 写出：省略 null、枚举写字符串、允许注释与尾逗号、中文不转义、可从字符串读数字。
    /// <para>用于下划线线缆：Grafana Loki 负载、Xsolla 与 TAPD 的 WebHook 请求体。</para>
    /// </summary>
    public static readonly JsonSerializerOptions FoundationSnakeCaseLower = MakeReadOnly(new JsonSerializerOptions(JsonHelper.DefaultOptions)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    });

    /// <summary>
    /// Foundation 默认的拷贝加 camelCase 写出，其余同 <see cref="FoundationSnakeCaseLower"/>。
    /// <para>用于 Google Play WebHook 请求体的读入与回写。</para>
    /// </summary>
    public static readonly JsonSerializerOptions FoundationCamelCase = MakeReadOnly(new JsonSerializerOptions(JsonHelper.DefaultOptions)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    });

    /// <summary>
    /// 内嵌 JSON 列（AttachmentsJson / Contents / ItemsJson 等 string 列内嵌对象集合）的序列化选项。
    /// <para>
    /// C270：HTTP 层的 long→string 契约只作用于响应属性级 long，不覆盖 string 属性内嵌的 JSON 内容；
    /// 内嵌集合里的雪花 Id（如 <c>GamePropItem.Id</c>）经 <see cref="JsonHelper.Serialize(object)"/>
    /// 会以裸 number 落库，前端 <c>JSON.parse</c> 即超 2^53 丢精度。此选项在 <see cref="JsonHelper.DefaultOptions"/>
    /// 拷贝基础上挂 <see cref="ApplyLongIdentifierStringContract"/>，
    /// 写方向 *Id 输出字符串；读方向 JsonHelper 自带 AllowReadingFromString，新旧形态均可读。
    /// </para>
    /// </summary>
    public static readonly JsonSerializerOptions Embedded = MakeReadOnly(ApplyLongIdentifierStringContract(new JsonSerializerOptions(JsonHelper.DefaultOptions)));

    /// <summary>
    /// 裸默认加宽松转义（中文与 &lt; &gt; &amp; ' + 不转义），其余同裸默认。
    /// <para>用于文件日志行的紧凑输出。</para>
    /// </summary>
    public static readonly JsonSerializerOptions PlainRelaxedEscaping = MakeReadOnly(new JsonSerializerOptions
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    /// <summary>
    /// 裸默认加宽松转义与缩进写出。
    /// <para>用于文件日志行按 JsonIndented 格式的输出。</para>
    /// </summary>
    public static readonly JsonSerializerOptions PlainIndentedRelaxedEscaping = MakeReadOnly(new JsonSerializerOptions(PlainRelaxedEscaping)
    {
        WriteIndented = true,
    });

    /// <summary>监控日志按运行时忽略规则缓存，不能在不同规则之间共享解析器。</summary>
    public static JsonSerializerOptions CreateMonitorLogging(IJsonTypeInfoResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        return MakeReadOnly(new JsonSerializerOptions(PlainRelaxedEscaping)
        {
            ReferenceHandler = ReferenceHandler.IgnoreCycles,
            TypeInfoResolver = resolver,
        });
    }

    /// <summary>Client 和 Hub 共用声明字段名与长整型标识符规则。</summary>
    public static void ConfigureGame(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.PropertyNamingPolicy = null;
        ApplyLongIdentifierStringContract(options);
    }

    /// <summary>
    /// 把刚创建的共享实例锁定为只读；尚未指定解析器的实例由框架补上反射默认解析器，
    /// 与实例首次参与序列化时的自动配置结果相同。
    /// </summary>
    private static JsonSerializerOptions MakeReadOnly(JsonSerializerOptions options)
    {
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }

    /// <summary>
    /// 创建已应用 Admin JSON 契约的选项实例。
    /// </summary>
    private static JsonSerializerOptions CreateAdmin()
    {
        var options = new JsonSerializerOptions();
        Configure(options);
        return MakeReadOnly(options);
    }

    /// <summary>
    /// 配置保持既有 Admin JSON 契约的 System.Text.Json 选项。
    /// </summary>
    public static void Configure(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        ConfigureGame(options);
        options.DictionaryKeyPolicy = null;
        options.PropertyNameCaseInsensitive = true;
        options.ReferenceHandler = ReferenceHandler.IgnoreCycles;
        options.Converters.Add(new LongListJsonConverter());
        options.Converters.Add(new LocalDateTimeJsonConverter());
    }

    /// <summary>
    /// 仅应用"Id 结尾 long 字符串化"契约（写出为字符串、可从字符串读回），不动其他选项。
    /// 供 Hub/Client host 在保持自身 JSON 选项（如 PascalCase）的前提下复用 Admin 同一规则。
    /// </summary>
    /// <remarks>整体替换 TypeInfoResolver；调用方若已有自定义 resolver 需自行合并（当前无此场景）。</remarks>
    public static JsonSerializerOptions ApplyLongIdentifierStringContract(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.TypeInfoResolver = CreateTypeInfoResolver();
        return options;
    }

    private static IJsonTypeInfoResolver CreateTypeInfoResolver(bool formatIdentifiers = true)
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(typeInfo =>
        {
            if (typeof(IHttpJsonResult).IsAssignableFrom(typeInfo.Type))
            {
                var retired = typeInfo.Properties.FirstOrDefault(property =>
                    string.Equals(property.Name, nameof(IHttpJsonResult.ErrorCode), StringComparison.OrdinalIgnoreCase));
                if (retired != null)
                {
                    typeInfo.Properties.Remove(retired);
                }
            }

            if (!formatIdentifiers)
            {
                return;
            }

            foreach (var property in typeInfo.Properties)
            {
                if (IsIdentifierProperty(property))
                {
                    property.NumberHandling = JsonNumberHandling.WriteAsString | JsonNumberHandling.AllowReadingFromString;
                }
            }
        });

        return resolver;
    }

    private static bool IsIdentifierProperty(JsonPropertyInfo property)
    {
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        return type == typeof(long) && IsLongIdentifierName(property.Name);
    }

    /// <summary>
    /// 标识属性名判定：以 "Id" 结尾（忽略大小写）或乐观锁版本号 RowVersion。序列化契约与 Swagger schema 契约
    /// （GameFrameX.Web.Core 的 LongIdentifierStringSchemaFilter）共用此判定，防止两份规则漂移。
    /// </summary>
    public static bool IsLongIdentifierName(string propertyName)
    {
        return propertyName.EndsWith("Id", StringComparison.OrdinalIgnoreCase)
               // RowVersion 由 SqlSugar ExecuteCommandWithOptLockAsync 生成雪花 long（同样超 2^53）：
               // 不字符串化会被 JS 舍入，前端写回比对必然失配（乐观锁恒 409）。
               || string.Equals(propertyName, "RowVersion", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// <see cref="List{T}"/> 元素字符串化（写出字符串、宽容读回数字/字符串）。
    /// <para>Id 结尾属性契约只覆盖对象属性；ownMenuList / roleMenuIdList 等雪花 id 列表接口
    /// 裸数字输出会被 JS JSON.parse 舍入（超出 2^53），前端与字符串 id 匹配必然失配。</para>
    /// </summary>
    private sealed class LongListJsonConverter : JsonConverter<List<long>>
    {
        public override List<long> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null)
            {
                return new List<long>();
            }

            var list = new List<long>();
            if (reader.TokenType != JsonTokenType.StartArray)
            {
                throw new JsonException($"期望 long 数组，实际 {reader.TokenType}");
            }

            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                list.Add(reader.TokenType == JsonTokenType.String
                             ? long.Parse(reader.GetString()!, CultureInfo.InvariantCulture)
                             : reader.GetInt64());
            }

            return list;
        }

        public override void Write(Utf8JsonWriter writer, List<long> value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (var item in value)
            {
                writer.WriteStringValue(item.ToString(CultureInfo.InvariantCulture));
            }

            writer.WriteEndArray();
        }
    }

    private sealed class LocalDateTimeJsonConverter : JsonConverter<DateTime>
    {
        private const string Format = "yyyy-MM-dd HH:mm:ss";

        public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var value = reader.GetString();
            if (DateTime.TryParseExact(value, Format, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var parsed))
            {
                return parsed;
            }

            return DateTime.Parse(value!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        }

        public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
        {
            var localValue = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
            writer.WriteStringValue(localValue.ToString(Format, CultureInfo.InvariantCulture));
        }
    }
}

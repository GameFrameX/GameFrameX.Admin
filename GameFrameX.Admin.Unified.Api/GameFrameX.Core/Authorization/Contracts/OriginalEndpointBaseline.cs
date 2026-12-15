using System.Security.Cryptography;
using System.Text;

namespace GameFrameX.Core.Authorization.Contracts;

/// <summary>校验原版端点的结构身份。原版记录仅作防漂移对照，记录命中本身不构成分类来源。</summary>
public sealed class OriginalEndpointBaseline
{
    private const string Resource = "GameFrameX.Authorization.OriginalImplementations";
    private const string Digest = "782ECC23B63F8C49BC9D3758254E5CE9F97D487BECEF8CE5C4F0AC81C46E00D7";
    private sealed record OriginalRow(string Flags, string Implementation);

    private readonly Dictionary<string, OriginalRow> _rows = new(StringComparer.Ordinal);

    private OriginalEndpointBaseline() { }

    /// <summary>从版本内只读资源装载；缺失、损坏时立即阻断。</summary>
    public static OriginalEndpointBaseline FromAssembly()
    {
        using var stream = typeof(OriginalEndpointBaseline).Assembly.GetManifestResourceStream(Resource);
        return Load(stream);
    }

    internal static OriginalEndpointBaseline Load(Stream? stream)
    {
        if (stream == null) throw new InvalidDataException($"缺少原版端点基线 {Resource}。");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        if (Convert.ToHexString(SHA256.HashData(buffer.ToArray())) != Digest)
            throw new InvalidDataException($"原版端点基线 {Resource} 摘要不符。");
        buffer.Position = 0;
        using var reader = new StreamReader(buffer, Encoding.UTF8);
        var baseline = new OriginalEndpointBaseline();
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split('\t');
            if (fields.Length != 5 || fields[0] != "web")
                throw new InvalidDataException($"原版端点基线 {Resource} 行格式错误。");
            var key = fields[1] + " " + fields[2];
            if (!baseline._rows.TryAdd(key, new OriginalRow(fields[3], fields[4])))
                throw new InvalidDataException("原版端点基线键重复：" + key);
        }
        return baseline;
    }

    /// <summary>返回既有键的实现替换或有效声明漂移。新键交由契约解析校验。</summary>
    public string? Validate(AuthorizationActionInput input, AuthorizationEndpointFlags flags)
    {
        var key = ApiEndpointIdentity.ToEndpointKey(input.HttpMethod, input.RoutePath);
        if (!_rows.TryGetValue(key, out var original)) return null;
        if (original.Implementation != EndpointImplementationIdentity.Of(input.ConcreteType, input.Action))
            return key + "：原版实现身份不匹配。";
        var actualFlags = string.Concat(new[] { flags.IsPublic, flags.IsAuthenticatedOnly, flags.IsPlatformScoped, flags.IsMixedScoped, flags.IsReadAction }
            .Select(flag => flag ? '1' : '0'));
        return original.Flags == actualFlags ? null : key + "：有效声明与原版不同（" + original.Flags + " → " + actualFlags + "）。";
    }
}

using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>
/// 目录与商品选项共用的规范化 JSON：对象键按序排列、无空白、数字保留原文，保证两端对同一内容算出同一摘要。
/// </summary>
/// <remarks>
/// Canonical JSON shared by catalogs and product selections: object keys sorted ordinally, no whitespace and numbers kept as written,
/// so both sides compute the same digest for the same content.
/// </remarks>
public static class GamePlayerOrderCanonicalJson
{
    /// <summary>
    /// 把 JSON 元素规范化为紧凑字符串。
    /// </summary>
    /// <remarks>
    /// Canonicalizes a JSON element into a compact string.
    /// </remarks>
    /// <param name="element">待规范化的 JSON 元素 / JSON element to canonicalize</param>
    /// <returns>规范化后的 JSON 文本 / Canonical JSON text</returns>
    public static string Canonicalize(JsonElement element)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            Write(writer, element);
            writer.Flush();

            return Encoding.UTF8.GetString(buffer.WrittenSpan);
        }
    }

    /// <summary>
    /// 计算 UTF-8 文本的 SHA-256 小写十六进制摘要。
    /// </summary>
    /// <remarks>
    /// Computes the lower-case hex SHA-256 digest of UTF-8 text.
    /// </remarks>
    /// <param name="text">待摘要的文本 / Text to digest</param>
    /// <returns>64 位十六进制摘要 / 64-character hex digest</returns>
    public static string Sha256Hex(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }

    private static void Write(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var names = element.EnumerateObject().Select(property => property.Name).ToArray();
                Array.Sort(names, StringComparer.Ordinal);
                writer.WriteStartObject();
                foreach (var name in names)
                {
                    writer.WritePropertyName(name);
                    Write(writer, element.GetProperty(name));
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    Write(writer, item);
                }

                writer.WriteEndArray();
                break;
            case JsonValueKind.String:
                writer.WriteStringValue(element.GetString());
                break;
            case JsonValueKind.Number:
                writer.WriteRawValue(element.GetRawText());
                break;
            case JsonValueKind.True:
                writer.WriteBooleanValue(true);
                break;
            case JsonValueKind.False:
                writer.WriteBooleanValue(false);
                break;
            default:
                writer.WriteNullValue();
                break;
        }
    }
}

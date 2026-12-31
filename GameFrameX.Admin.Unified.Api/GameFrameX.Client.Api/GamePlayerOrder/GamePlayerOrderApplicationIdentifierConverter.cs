using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.GamePlayerOrder;

/// <summary>仅建单应用标识要求 JSON 整数。宿主默认的 long 标识规则同时接受字符串。</summary>
internal sealed class GamePlayerOrderApplicationIdentifierConverter : JsonConverter<long>
{
    public override long Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.Number || !reader.TryGetInt64(out var value))
        {
            throw new JsonException();
        }

        return value;
    }

    public override void Write(Utf8JsonWriter writer, long value, JsonSerializerOptions options)
    {
        writer.WriteNumberValue(value);
    }
}

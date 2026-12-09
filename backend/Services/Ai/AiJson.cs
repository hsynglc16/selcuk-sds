using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;
using SelcukSDS.Api.Common;

namespace SelcukSDS.Api.Services.Ai;

/// <summary>JSON helpers for prompts, response schemas (Gemini OpenAPI subset) and model output parsing.</summary>
internal static class AiJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString
    };

    public static string Serialize(object value) => JsonSerializer.Serialize(value, Options);

    public static T Deserialize<T>(string json) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options)
                ?? throw new AiUpstreamException("Yapay zekâ yanıtı beklenen biçimde değil.", code: ErrorCodes.AiInvalidResponse);
        }
        catch (JsonException ex)
        {
            throw new AiUpstreamException("Yapay zekâ yanıtı beklenen biçimde değil.", ex, ErrorCodes.AiInvalidResponse);
        }
    }

    public static JsonObject Obj(JsonObject properties, params string[] required)
    {
        var schema = new JsonObject { ["type"] = "OBJECT", ["properties"] = properties };
        if (required.Length > 0)
        {
            schema["required"] = new JsonArray(required.Select(r => (JsonNode)JsonValue.Create(r)!).ToArray());
        }
        return schema;
    }

    public static JsonObject Arr(JsonObject items) => new() { ["type"] = "ARRAY", ["items"] = items };

    public static JsonObject Str(bool nullable = false, params string[] enumValues)
    {
        var schema = Scalar("STRING", nullable);
        if (enumValues.Length > 0)
        {
            schema["enum"] = new JsonArray(enumValues.Select(v => (JsonNode)JsonValue.Create(v)!).ToArray());
        }
        return schema;
    }

    public static JsonObject Int(bool nullable = false) => Scalar("INTEGER", nullable);
    public static JsonObject Num(bool nullable = false) => Scalar("NUMBER", nullable);
    public static JsonObject Bool() => Scalar("BOOLEAN", false);

    private static JsonObject Scalar(string type, bool nullable)
    {
        var schema = new JsonObject { ["type"] = type };
        if (nullable) schema["nullable"] = true;
        return schema;
    }
}

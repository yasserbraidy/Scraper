using System.Text.Json;
using System.Text.Json.Nodes;
using Scraper.Domain.Graph;

namespace Scraper.Application.Features.Graph;

/// <summary>
/// The strict JSON schema for OpenAI structured outputs, generated from the ontology so the two cannot drift apart: the model
/// can only name the node and edge types that exist, and every field is required (strict mode). Properties that do not apply
/// to an edge type are sent as null and dropped by the validator.
/// </summary>
public static class ExtractionSchema
{
    public const string Name = "kg_extraction";

    public static string Build()
    {
        static JsonObject Str() => new() { ["type"] = "string" };
        static JsonObject Enum(IEnumerable<string> values) => new() { ["type"] = "string", ["enum"] = new JsonArray(values.Select(v => (JsonNode?)v).ToArray()) };
        static JsonObject Nullable(params string[] types) => new() { ["type"] = new JsonArray(types.Select(v => (JsonNode?)v).ToArray()) };

        var kind = new JsonObject { ["type"] = new JsonArray("string", "null"), ["enum"] = new JsonArray([.. Ontology.SkillKinds.Select(v => (JsonNode?)v), null]) };
        var props = new JsonObject
        {
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["required"] = new JsonArray("kind", "remote", "min", "max", "currency", "period"),
            ["properties"] = new JsonObject
            {
                ["kind"] = kind,
                ["remote"] = Nullable("boolean", "null"),
                ["min"] = Nullable("number", "null"),
                ["max"] = Nullable("number", "null"),
                ["currency"] = Nullable("string", "null"),
                ["period"] = new JsonObject { ["type"] = new JsonArray("string", "null"), ["enum"] = new JsonArray([.. Ontology.SalaryPeriods.Select(v => (JsonNode?)v), null]) }
            }
        };
        var node = new JsonObject
        {
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["required"] = new JsonArray("ref", "type", "name"),
            ["properties"] = new JsonObject { ["ref"] = Str(), ["type"] = Enum(Ontology.ModelNodeTypes), ["name"] = Str() }
        };
        var edge = new JsonObject
        {
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["required"] = new JsonArray("type", "source", "target", "props", "span"),
            ["properties"] = new JsonObject
            {
                ["type"] = Enum(Ontology.ModelEdgeTypes),
                ["source"] = Str(),
                ["target"] = Str(),
                ["props"] = props,
                ["span"] = Str()
            }
        };
        var root = new JsonObject
        {
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["required"] = new JsonArray("nodes", "edges"),
            ["properties"] = new JsonObject
            {
                ["nodes"] = new JsonObject { ["type"] = "array", ["items"] = node },
                ["edges"] = new JsonObject { ["type"] = "array", ["items"] = edge }
            }
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
    }
}

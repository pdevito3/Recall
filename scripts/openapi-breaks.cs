#!/usr/bin/env dotnet

// Fails when the v1 OpenAPI document of a branch removes or retypes a route or a property that the base document has.
// A released client reads the v1 contract, so a change may add to it, but not take from it.
//
//   git show HEAD^1:Recall.Server/openapi/Recall.Server.json > /tmp/base-v1.json
//   dotnet run scripts/openapi-breaks.cs -- /tmp/base-v1.json Recall.Server/openapi/Recall.Server.json
//
// To make a change that breaks a client, keep the v1 route and add the change in a new API version. See
// docs/backend.md#api-versioning.

using System.Text.Json;

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: dotnet run scripts/openapi-breaks.cs -- <base v1 document> <branch v1 document>");
    return 2;
}

using var released = JsonDocument.Parse(File.ReadAllText(args[0]));
using var current = JsonDocument.Parse(File.ReadAllText(args[1]));
const string Fix = "A released client reads it. Restore it, or make the change in a new API version (docs/backend.md#api-versioning).";

var breaks = new List<string>();
var currentPaths = Child(current.RootElement, "paths");
foreach (var path in Child(released.RootElement, "paths").EnumerateObject())
{
    var currentPath = Child(currentPaths, path.Name);
    foreach (var operation in path.Value.EnumerateObject())
    {
        if (Child(currentPath, operation.Name).ValueKind != JsonValueKind.Object)
            breaks.Add($"{operation.Name.ToUpperInvariant()} {path.Name}: the branch removed this released v1 route. {Fix}");
    }
}

var currentSchemas = Child(Child(current.RootElement, "components"), "schemas");
foreach (var schema in Child(Child(released.RootElement, "components"), "schemas").EnumerateObject())
{
    var currentProperties = Child(Child(currentSchemas, schema.Name), "properties");
    if (currentProperties.ValueKind != JsonValueKind.Object)
        continue;

    foreach (var property in Child(schema.Value, "properties").EnumerateObject())
    {
        var now = Child(currentProperties, property.Name);
        if (now.ValueKind != JsonValueKind.Object)
            breaks.Add($"{schema.Name}.{property.Name}: the branch removed this released v1 property. {Fix}");
        else if (TypeOf(property.Value) != TypeOf(now))
            breaks.Add($"{schema.Name}.{property.Name}: the branch changed its type from {TypeOf(property.Value)} to {TypeOf(now)}. {Fix}");
    }
}

foreach (var line in breaks)
    Console.Error.WriteLine(line);
Console.WriteLine(breaks.Count == 0 ? "The v1 contract keeps each released route and property." : $"{breaks.Count} breaking changes of the v1 contract.");
return breaks.Count == 0 ? 0 : 1;

static JsonElement Child(JsonElement element, string name)
    => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var child) ? child : default;

// The type, the format, and the referenced schema of a property, and the same for the items of an array
static string TypeOf(JsonElement schema)
{
    if (schema.ValueKind != JsonValueKind.Object)
        return "";

    var type = Child(schema, "type") switch
    {
        { ValueKind: JsonValueKind.String } one => one.GetString()!,
        { ValueKind: JsonValueKind.Array } many => string.Join('|', many.EnumerateArray().Select(t => t.GetString()).Order(StringComparer.Ordinal)),
        _ => "",
    };
    var format = Child(schema, "format") is { ValueKind: JsonValueKind.String } f ? $" {f.GetString()}" : "";
    var reference = Child(schema, "$ref") is { ValueKind: JsonValueKind.String } r ? r.GetString()!.Split('/')[^1] : "";
    JsonElement[] lists = [Child(schema, "oneOf"), Child(schema, "anyOf"), Child(schema, "allOf")];
    var variants = lists
        .Where(list => list.ValueKind == JsonValueKind.Array)
        .SelectMany(list => list.EnumerateArray().Select(TypeOf))
        .Order(StringComparer.Ordinal);
    var items = Child(schema, "items") is { ValueKind: JsonValueKind.Object } i ? $"[{TypeOf(i)}]" : "";
    return $"{type}{format}{reference}{items}{string.Join('|', variants)}".Trim();
}

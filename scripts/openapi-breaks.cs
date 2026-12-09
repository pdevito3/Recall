#!/usr/bin/env dotnet

// When the contract freeze is on, fails when the v1 OpenAPI document removes or retypes a route or a body value that
// its baseline has. A released client reads the v1 contract, so a change may add to it, but not take from it. When the
// freeze is off, it says so and passes. See docs/backend.md#freeze-the-released-contracts.
//
//   dotnet run scripts/openapi-breaks.cs                checks the document against the baseline
//   dotnet run scripts/openapi-breaks.cs -- --write     writes the baseline from the document
//
// The check writes an addition into the baseline and fails, so that CI fails until the baseline is committed. With the
// CI variable set, it writes nothing. To make a change that breaks a client, keep the v1 route and add the change in a
// new API version. See docs/backend.md#api-versioning.
//
// A body line names the operation, the request or the status, the media type, and the JSON path of the value, not the
// schema name, because a client never sees a schema name. A renamed schema is not a break, and a renamed schema that
// drops a property is.

// Nothing publishes this script, so it needs no native AOT packages.
#:property PublishAot=false

using System.Text.Json;
using System.Xml.Linq;

const string DocumentFile = "Recall.Server/openapi/Recall.Server.json";
const string BaselineFile = "tests/Recall.FunctionalTests/FunctionalTests/OpenApi/released-v1-contract.txt";
const string Fix = "A released client reads it. Restore it, or make the change in a new API version (docs/backend.md#api-versioning).";
string[] header =
[
    "# The routes and the body values of the released v1 OpenAPI contract of the Server, one on each line:",
    "# route METHOD path",
    "# body METHOD path request|status media-type $.json.path: type",
    "# A released route or body value is not removed or retyped. See scripts/openapi-breaks.cs.",
];

var write = args is ["--write"];
if (!write && args.Length > 0)
{
    Console.Error.WriteLine("Usage: dotnet run scripts/openapi-breaks.cs [-- --write]");
    return 2;
}

// SAFETY: dotnet run sets EntryPointFileDirectoryPath for a file-based script.
var root = Path.GetFullPath(Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!, ".."));
var freeze = XDocument.Load(Path.Combine(root, "Directory.Build.props")).Descendants("FreezeContracts").FirstOrDefault()?.Value.Trim();
if (!string.Equals(freeze, "true", StringComparison.OrdinalIgnoreCase))
{
    Console.WriteLine("The contract freeze is off, so the v1 contract is not checked. To turn it on, set FreezeContracts "
        + "to true in Directory.Build.props, then run `dotnet run scripts/freeze-contracts.cs`. See "
        + "docs/backend.md#freeze-the-released-contracts.");
    return write ? 1 : 0;
}

using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, DocumentFile)));
var current = Entries(document.RootElement);
var baselinePath = Path.Combine(root, BaselineFile);
if (write)
{
    if (InCi())
    {
        Console.Error.WriteLine("The CI variable is set, so the script writes no baseline: a CI run that writes the "
            + "baseline from the document cannot fail. If your shell sets CI by accident, run "
            + "`env -u CI dotnet run scripts/openapi-breaks.cs -- --write`.");
        return 1;
    }

    WriteBaseline();
    Console.WriteLine($"Wrote {BaselineFile}.");
    return 0;
}

var released = File.Exists(baselinePath)
    ? File.ReadAllLines(baselinePath).Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#')).ToList()
    : [];
if (released.Count == 0)
{
    Console.Error.WriteLine($"The contract freeze is on, and the baseline {BaselineFile} is missing or has no entry. Run "
        + "`dotnet run scripts/freeze-contracts.cs` to write it, or set FreezeContracts to false in Directory.Build.props.");
    return 1;
}

var currentSet = current.ToHashSet(StringComparer.Ordinal);
var currentBodies = current.Where(e => e.StartsWith("body ", StringComparison.Ordinal))
    .ToDictionary(KeyOf, StringComparer.Ordinal);
var removedRoutes = released.Where(e => e.StartsWith("route ", StringComparison.Ordinal) && !currentSet.Contains(e))
    .Select(e => e["route ".Length..])
    .ToHashSet(StringComparer.Ordinal);
var breaks = new List<string>();
foreach (var entry in released.Where(e => !currentSet.Contains(e)))
{
    if (entry.StartsWith("route ", StringComparison.Ordinal))
    {
        breaks.Add($"{entry["route ".Length..]}: the branch removed this released v1 route. {Fix}");
        continue;
    }

    var key = KeyOf(entry);
    var value = key["body ".Length..];
    if (removedRoutes.Any(route => value.StartsWith($"{route} ", StringComparison.Ordinal)))
        continue;
    breaks.Add(currentBodies.TryGetValue(key, out var now)
        ? $"{value}: the branch changed its type from {TypeIn(entry)} to {TypeIn(now)}. {Fix}"
        : $"{value}: the branch removed this released v1 value. {Fix}");
}

foreach (var line in breaks)
    Console.Error.WriteLine(line);
if (breaks.Count > 0)
{
    Console.Error.WriteLine($"{breaks.Count} breaking changes of the v1 contract.");
    return 1;
}

if (currentSet.SetEquals(released))
{
    Console.WriteLine("The v1 contract keeps each released route and body value.");
    return 0;
}

// An addition. A CI run that writes the baseline from the code cannot fail, so CI only reports it.
if (InCi())
{
    Console.Error.WriteLine($"The v1 contract changed, and {BaselineFile} does not have the change. Run "
        + "`dotnet run scripts/openapi-breaks.cs` to write it, and commit the file with the change.");
    return 1;
}

WriteBaseline();
Console.Error.WriteLine($"The script wrote the additions of the v1 contract into {BaselineFile}. Commit the file with the change.");
return 1;

void WriteBaseline() => File.WriteAllLines(baselinePath, [.. header, .. current]);

static bool InCi() => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI"));

static string KeyOf(string entry) => entry[..entry.LastIndexOf(": ", StringComparison.Ordinal)];

static string TypeIn(string entry) => entry[(entry.LastIndexOf(": ", StringComparison.Ordinal) + 2)..];

// One line for each route, and one for each value of each request and response body, in a fixed order
static List<string> Entries(JsonElement document)
{
    var schemas = Child(Child(document, "components"), "schemas");
    var routes = new List<string>();
    // Variants can give one path more than one type, so the types of a path are merged
    var values = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
    var paths = Child(document, "paths");
    if (paths.ValueKind != JsonValueKind.Object)
        return routes;

    foreach (var path in paths.EnumerateObject())
    {
        foreach (var operation in path.Value.EnumerateObject().Where(o => o.Value.ValueKind == JsonValueKind.Object))
        {
            var route = $"{operation.Name.ToUpperInvariant()} {path.Name}";
            routes.Add($"route {route}");
            var bodies = Child(Child(operation.Value, "requestBody"), "content") is { ValueKind: JsonValueKind.Object } request
                ? request.EnumerateObject().Select(media => (Where: $"request {media.Name}", media.Value))
                : [];
            if (Child(operation.Value, "responses") is { ValueKind: JsonValueKind.Object } responses)
            {
                bodies = bodies.Concat(responses.EnumerateObject()
                    .Where(status => Child(status.Value, "content").ValueKind == JsonValueKind.Object)
                    .SelectMany(status => Child(status.Value, "content").EnumerateObject()
                        .Select(media => (Where: $"{status.Name} {media.Name}", media.Value))));
            }

            foreach (var (where, media) in bodies)
            {
                Walk(schemas, Child(media, "schema"), "$", [], (value, type) =>
                {
                    var key = $"body {route} {where} {value}";
                    if (!values.TryGetValue(key, out var types))
                        values[key] = types = new SortedSet<string>(StringComparer.Ordinal);
                    types.UnionWith(type.Split('|'));
                });
            }
        }
    }

    return
    [
        .. routes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal),
        .. values.Select(value => $"{value.Key}: {string.Join('|', value.Value.Count > 1 ? value.Value.Where(t => t != "any") : value.Value)}"),
    ];
}

// Writes the type of the value at a JSON path, then each value inside it. A schema that refers to itself stops at its
// second visit.
static void Walk(JsonElement schemas, JsonElement schema, string path, HashSet<string> seen, Action<string, string> emit)
{
    emit(path, TypeOf(schemas, schema));
    WalkInside(schemas, schema, path, seen, emit);
}

static void WalkInside(JsonElement schemas, JsonElement schema, string path, HashSet<string> seen, Action<string, string> emit)
{
    if (schema.ValueKind != JsonValueKind.Object)
        return;
    if (Child(schema, "$ref") is { ValueKind: JsonValueKind.String } reference)
    {
        var name = reference.GetString()!.Split('/')[^1];
        if (seen.Contains(name))
            return;
        WalkInside(schemas, Child(schemas, name), path, [.. seen, name], emit);
        return;
    }

    if (Child(schema, "properties") is { ValueKind: JsonValueKind.Object } properties)
    {
        foreach (var property in properties.EnumerateObject())
            Walk(schemas, property.Value, $"{path}.{property.Name}", seen, emit);
    }

    if (Child(schema, "items") is { ValueKind: JsonValueKind.Object } items)
        Walk(schemas, items, $"{path}[]", seen, emit);
    if (Child(schema, "additionalProperties") is { ValueKind: JsonValueKind.Object } values)
        Walk(schemas, values, $"{path}{{}}", seen, emit);
    foreach (var variant in Variants(schema))
        WalkInside(schemas, variant, path, seen, emit);
}

// The type and the format of a value, with the types of each variant, and with no schema name
static string TypeOf(JsonElement schemas, JsonElement schema)
{
    if (schema.ValueKind != JsonValueKind.Object)
        return "any";
    if (Child(schema, "$ref") is { ValueKind: JsonValueKind.String } reference)
        return TypeOf(schemas, Child(schemas, reference.GetString()!.Split('/')[^1]));

    var format = Child(schema, "format") is { ValueKind: JsonValueKind.String } f ? $" {f.GetString()}" : "";
    var types = Child(schema, "type") switch
    {
        { ValueKind: JsonValueKind.String } one => new[] { one.GetString()! },
        { ValueKind: JsonValueKind.Array } many => [.. many.EnumerateArray().Select(t => t.GetString()!)],
        _ when Child(schema, "properties").ValueKind == JsonValueKind.Object => ["object"],
        _ => [],
    };
    var parts = types.Select(type => type == "null" ? type : $"{type}{format}")
        .Concat(Variants(schema).SelectMany(variant => TypeOf(schemas, variant).Split('|')))
        .Where(part => part != "any")
        .Distinct(StringComparer.Ordinal)
        .Order(StringComparer.Ordinal)
        .ToList();
    return parts.Count == 0 ? "any" : string.Join('|', parts);
}

static IEnumerable<JsonElement> Variants(JsonElement schema)
    => new[] { Child(schema, "oneOf"), Child(schema, "anyOf"), Child(schema, "allOf") }
        .Where(list => list.ValueKind == JsonValueKind.Array)
        .SelectMany(list => list.EnumerateArray());

static JsonElement Child(JsonElement element, string name)
    => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var child) ? child : default;

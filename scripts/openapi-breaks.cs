#!/usr/bin/env dotnet

// When the contract freeze is on, fails when the v1 OpenAPI document removes or retypes a route or a property that its
// baseline has. A released client reads the v1 contract, so a change may add to it, but not take from it. When the
// freeze is off, it says so and passes. See docs/backend.md#freeze-the-released-contracts.
//
//   dotnet run scripts/openapi-breaks.cs                checks the document against the baseline
//   dotnet run scripts/openapi-breaks.cs -- --write     writes the baseline from the document
//
// The check writes an addition into the baseline and fails, so that CI fails until the baseline is committed. With the
// CI variable set, it writes nothing. To make a change that breaks a client, keep the v1 route and add the change in a
// new API version. See docs/backend.md#api-versioning.

// Nothing publishes this script, so it needs no native AOT packages.
#:property PublishAot=false

using System.Text.Json;
using System.Xml.Linq;

const string DocumentFile = "Recall.Server/openapi/Recall.Server.json";
const string BaselineFile = "tests/Recall.FunctionalTests/FunctionalTests/OpenApi/released-v1-contract.txt";
const string Fix = "A released client reads it. Restore it, or make the change in a new API version (docs/backend.md#api-versioning).";
string[] header =
[
    "# The routes and the properties of the released v1 OpenAPI contract of the Server, one on each line:",
    "# route METHOD path",
    "# property Schema.name: type",
    "# A released route or property is not removed or retyped. See scripts/openapi-breaks.cs.",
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
var currentSchemas = current.Where(e => e.StartsWith("property ", StringComparison.Ordinal)).Select(SchemaOf).ToHashSet(StringComparer.Ordinal);
var currentProperties = current.Where(e => e.StartsWith("property ", StringComparison.Ordinal))
    .ToDictionary(e => e[..e.IndexOf(": ", StringComparison.Ordinal)], StringComparer.Ordinal);
var breaks = new List<string>();
foreach (var entry in released.Where(e => !currentSet.Contains(e)))
{
    if (entry.StartsWith("route ", StringComparison.Ordinal))
    {
        breaks.Add($"{entry["route ".Length..]}: the branch removed this released v1 route. {Fix}");
        continue;
    }

    // A schema that is gone was renamed, and a client does not read the name of a schema.
    if (!currentSchemas.Contains(SchemaOf(entry)))
        continue;

    var name = entry[..entry.IndexOf(": ", StringComparison.Ordinal)];
    var property = name["property ".Length..];
    breaks.Add(currentProperties.TryGetValue(name, out var now)
        ? $"{property}: the branch changed its type from {TypeIn(entry)} to {TypeIn(now)}. {Fix}"
        : $"{property}: the branch removed this released v1 property. {Fix}");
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
    Console.WriteLine("The v1 contract keeps each released route and property.");
    return 0;
}

// An addition, or the lines of a renamed schema. A run that writes the baseline from the code cannot fail, so CI only
// reports the change.
if (Environment.GetEnvironmentVariable("CI") is not null)
{
    Console.Error.WriteLine($"The v1 contract changed, and {BaselineFile} does not have the change. Run "
        + "`dotnet run scripts/openapi-breaks.cs` to write it, and commit the file with the change.");
    return 1;
}

WriteBaseline();
Console.Error.WriteLine($"The script wrote the additions of the v1 contract into {BaselineFile}. Commit the file with the change.");
return 1;

void WriteBaseline() => File.WriteAllLines(baselinePath, [.. header, .. current]);

static string SchemaOf(string entry) => entry["property ".Length..entry.IndexOf('.', StringComparison.Ordinal)];

static string TypeIn(string entry) => entry[(entry.IndexOf(": ", StringComparison.Ordinal) + 2)..];

// One line for each route and each property of a schema, in a fixed order
static List<string> Entries(JsonElement document)
{
    var routes = Child(document, "paths").ValueKind == JsonValueKind.Object
        ? Child(document, "paths").EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject()
                .Where(operation => operation.Value.ValueKind == JsonValueKind.Object)
                .Select(operation => $"route {operation.Name.ToUpperInvariant()} {path.Name}"))
        : [];
    var schemas = Child(Child(document, "components"), "schemas");
    var properties = schemas.ValueKind == JsonValueKind.Object
        ? schemas.EnumerateObject()
            .Where(schema => Child(schema.Value, "properties").ValueKind == JsonValueKind.Object)
            .SelectMany(schema => Child(schema.Value, "properties").EnumerateObject()
                .Select(property => $"property {schema.Name}.{property.Name}: {TypeOf(property.Value)}"))
        : [];
    return [.. routes.Order(StringComparer.Ordinal), .. properties.Order(StringComparer.Ordinal)];
}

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

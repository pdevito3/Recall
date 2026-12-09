#!/usr/bin/env dotnet

// Nothing publishes this script, so it needs no native AOT packages.
#:property PublishAot=false

using System.Text.Json;
using System.Xml.Linq;

const string DocumentFile = "Recall.Server/openapi/Recall.Server.json";
const string BaselineFile = "tests/Recall.FunctionalTests/FunctionalTests/OpenApi/released-v1-contract.txt";
const string Fix = "Undo the change, or make it in a new API version (docs/backend.md#api-versioning).";
string[] header =
[
    "# The routes, the parameters, and the body values of the released v1 OpenAPI contract of the Server, one on each line:",
    "# route METHOD path",
    "# param METHOD path query|header|cookie name: type [required] [enum[values]]",
    "# param METHOD path path #place: type [required] [enum[values]]",
    "# body METHOD path request|status media-type $.json.path: type [required] [enum[values]]",
    "# A released client keeps working: see scripts/openapi-breaks.cs for the rules.",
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

var breaks = Breaks(released, current);
foreach (var line in breaks)
    Console.Error.WriteLine(line);
if (breaks.Count > 0)
{
    Console.Error.WriteLine($"{breaks.Count} breaking changes of the v1 contract.");
    return 1;
}

if (current.ToHashSet(StringComparer.Ordinal).SetEquals(released))
{
    Console.WriteLine("The v1 contract keeps each released route, parameter, and body value.");
    return 0;
}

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

// The breaks of each released entry, and of each new entry that a released client does not send. A request value may
// accept more than it did, and a response value may give less than it did, but not the other way.
static List<string> Breaks(List<string> released, List<string> current)
{
    var was = released.Select(Entry.Parse).ToDictionary(e => e.Key, StringComparer.Ordinal);
    var now = current.Select(Entry.Parse).ToDictionary(e => e.Key, StringComparer.Ordinal);
    var removedRoutes = was.Values.Where(e => e.Kind == "route" && !now.ContainsKey(e.Key)).Select(e => e.Route).ToHashSet(StringComparer.Ordinal);
    var breaks = new List<string>();
    foreach (var old in was.Values.Where(e => e.Kind == "route" || !removedRoutes.Contains(e.Route)))
    {
        if (!now.TryGetValue(old.Key, out var changed))
            breaks.Add($"{old.Name}: the branch removed this released v1 {old.Noun}. {Fix}");
        else
            breaks.AddRange(old.Changes(changed).Select(change => $"{old.Name}: {change}. {Fix}"));
    }

    breaks.AddRange(now.Values
        .Where(e => e.Kind != "route" && e.IsRequest && e.Required && !was.ContainsKey(e.Key)
            && was.ContainsKey(e.Parent) && !removedRoutes.Contains(e.Route))
        .Select(e => $"{e.Name}: the branch added this required {e.Noun}, which a released client does not send. Make it "
            + "optional, or make the change in a new API version (docs/backend.md#api-versioning)."));
    return breaks;
}

static List<string> Entries(JsonElement document)
{
    var schemas = Child(Child(document, "components"), "schemas");
    var entries = new SortedDictionary<string, Entry>(StringComparer.Ordinal);
    void Add(Entry entry)
        => entries[entry.Key] = entries.TryGetValue(entry.Key, out var other) ? other.Merge(entry) : entry;

    var paths = Child(document, "paths");
    if (paths.ValueKind != JsonValueKind.Object)
        return [];

    foreach (var path in paths.EnumerateObject())
    {
        foreach (var operation in path.Value.EnumerateObject().Where(o => o.Value.ValueKind == JsonValueKind.Object))
        {
            // A client sends a path value by its place, not its name, so a renamed path parameter is not a break
            var route = $"{operation.Name.ToUpperInvariant()} {PathParameter().Replace(path.Name, "{}")}";
            var places = PathParameter().Matches(path.Name).Select(m => m.Value[1..^1]).ToList();
            Add(new Entry("route", route, "", [], false, null));
            var parameters = Child(operation.Value, "parameters") is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray() : default;
            foreach (var parameter in parameters)
            {
                var (place, name) = (Text(Child(parameter, "in")), Text(Child(parameter, "name")));
                var (types, values) = Describe(schemas, Child(parameter, "schema"));
                Add(new Entry("param", route, place == "path" ? $"path #{places.IndexOf(name!)}" : $"{place} {name}", types,
                    Child(parameter, "required").ValueKind == JsonValueKind.True, values));
            }

            var requestBody = Child(operation.Value, "requestBody");
            var bodyRequired = Child(requestBody, "required").ValueKind == JsonValueKind.True;
            var bodies = Child(requestBody, "content") is { ValueKind: JsonValueKind.Object } request
                ? request.EnumerateObject().Select(media => (Where: $"request {media.Name}", media.Value, Required: bodyRequired))
                : [];
            if (Child(operation.Value, "responses") is { ValueKind: JsonValueKind.Object } responses)
            {
                bodies = bodies.Concat(responses.EnumerateObject()
                    .Where(status => Child(status.Value, "content").ValueKind == JsonValueKind.Object)
                    .SelectMany(status => Child(status.Value, "content").EnumerateObject()
                        .Select(media => (Where: $"{status.Name} {media.Name}", media.Value, Required: false))));
            }

            foreach (var (where, media, required) in bodies)
                Walk(schemas, Child(media, "schema"), "$", required, [], (value, schema, required) =>
                {
                    var (types, values) = Describe(schemas, schema);
                    Add(new Entry("body", route, $"{where} {value}", types, required, values));
                });
        }
    }

    return [.. entries.Values.OrderBy(e => e.Kind != "route").ThenBy(e => e.Key, StringComparer.Ordinal).Select(e => e.ToString())];
}

static void Walk(JsonElement schemas, JsonElement schema, string path, bool required, HashSet<string> seen,
    Action<string, JsonElement, bool> emit)
{
    emit(path, schema, required);
    WalkInside(schemas, schema, path, seen, emit);
}

static void WalkInside(JsonElement schemas, JsonElement schema, string path, HashSet<string> seen, Action<string, JsonElement, bool> emit)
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
        var required = Child(schema, "required") is { ValueKind: JsonValueKind.Array } names
            ? names.EnumerateArray().Select(n => n.GetString()).ToHashSet(StringComparer.Ordinal)
            : [];
        foreach (var property in properties.EnumerateObject())
            Walk(schemas, property.Value, $"{path}.{property.Name}", required.Contains(property.Name), seen, emit);
    }

    if (Child(schema, "items") is { ValueKind: JsonValueKind.Object } items)
        Walk(schemas, items, $"{path}[]", false, seen, emit);
    if (Child(schema, "additionalProperties") is { ValueKind: JsonValueKind.Object } values)
        Walk(schemas, values, $"{path}{{}}", false, seen, emit);
    foreach (var variant in Variants(schema))
        WalkInside(schemas, variant, path, seen, emit);
}

// The types with their formats, and the enum values, of a value, with no schema name
static (SortedSet<string> Types, SortedSet<string>? Values) Describe(JsonElement schemas, JsonElement schema)
{
    if (schema.ValueKind != JsonValueKind.Object)
        return (["any"], null);
    if (Child(schema, "$ref") is { ValueKind: JsonValueKind.String } reference)
        return Describe(schemas, Child(schemas, reference.GetString()!.Split('/')[^1]));

    var format = Child(schema, "format") is { ValueKind: JsonValueKind.String } f ? $" {f.GetString()}" : "";
    var types = Child(schema, "type") switch
    {
        { ValueKind: JsonValueKind.String } one => new[] { one.GetString()! },
        { ValueKind: JsonValueKind.Array } many => [.. many.EnumerateArray().Select(t => t.GetString()!)],
        _ when Child(schema, "properties").ValueKind == JsonValueKind.Object => ["object"],
        _ => [],
    };
    var all = new SortedSet<string>(types.Select(type => type == "null" ? type : $"{type}{format}"), StringComparer.Ordinal);
    SortedSet<string>? values = Child(schema, "enum") is { ValueKind: JsonValueKind.Array } list
        ? new(list.EnumerateArray().Select(v => v.ToString()), StringComparer.Ordinal)
        : null;
    foreach (var variant in Variants(schema))
    {
        var (variantTypes, variantValues) = Describe(schemas, variant);
        all.UnionWith(variantTypes);
        if (variantValues is not null)
            (values ??= new(StringComparer.Ordinal)).UnionWith(variantValues);
    }

    if (all.Count > 1)
        all.Remove("any");
    return (all.Count == 0 ? ["any"] : all, values);
}

static IEnumerable<JsonElement> Variants(JsonElement schema)
    => new[] { Child(schema, "oneOf"), Child(schema, "anyOf"), Child(schema, "allOf") }
        .Where(list => list.ValueKind == JsonValueKind.Array)
        .SelectMany(list => list.EnumerateArray());

static string? Text(JsonElement element) => element.ValueKind == JsonValueKind.String ? element.GetString() : null;

static JsonElement Child(JsonElement element, string name)
    => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var child) ? child : default;

/// <summary>One line of the contract: a route, a parameter, or a body value.</summary>
internal sealed record Entry(string Kind, string Route, string Where, SortedSet<string> Types, bool Required, SortedSet<string>? Values)
{
    public string Key => Kind == "route" ? $"route {Route}" : $"{Kind} {Route} {Where}";

    public string Name => Kind == "route" ? Route : $"{Route} {Where}";

    public string Noun => Kind switch { "route" => "route", "param" => "parameter", _ => "value" };

    public bool IsRequest => Kind == "param" || Where.StartsWith("request ", StringComparison.Ordinal);

    // The key of the entry that holds this one: the route of a parameter or a body, or the object of a body value
    public string Parent
    {
        get
        {
            var path = Kind == "param" ? "" : Where[(Where.IndexOf(" $", StringComparison.Ordinal) + 1)..];
            var dot = path.LastIndexOf('.');
            return dot < 0 ? $"route {Route}" : $"{Kind} {Route} {Where[..(Where.Length - path.Length + dot)]}";
        }
    }

    public Entry Merge(Entry other)
    {
        var types = new SortedSet<string>(Types.Union(other.Types), StringComparer.Ordinal);
        if (types.Count > 1)
            types.Remove("any");
        SortedSet<string>? values = Values is null && other.Values is null
            ? null
            : new((Values ?? []).Union(other.Values ?? []), StringComparer.Ordinal);
        return this with { Types = types, Required = Required || other.Required, Values = values };
    }

    /// <summary>The changes from this released entry to <paramref name="now"/> that a released client cannot take.</summary>
    public IEnumerable<string> Changes(Entry now)
    {
        // A request value may take more types, and a response value may give fewer
        var (wider, narrower) = IsRequest ? (now.Types, Types) : (Types, now.Types);
        if (!wider.Contains("any") && !narrower.IsSubsetOf(wider))
            yield return $"the branch changed its type from {string.Join('|', Types)} to {string.Join('|', now.Types)}";
        if (IsRequest && !Required && now.Required)
            yield return "the branch made it required, and a released client may not send it";
        if (!IsRequest && Required && !now.Required)
            yield return "the branch made it optional, and a released client reads it each time";
        var (more, fewer) = IsRequest ? (now.Values, Values) : (Values, now.Values);
        if (fewer is null ? more is not null : more is not null && !fewer.IsSubsetOf(more))
        {
            yield return $"the branch changed its values from {ListOf(Values)} to {ListOf(now.Values)}"
                + (IsRequest ? ", and a released client may send a value that it no longer takes" : ", and a released client may not know a new value");
        }
    }

    // The enum values go last, as a JSON array, because a value can have any character in it
    public override string ToString()
        => Kind == "route" ? Key : $"{Key}: {string.Join('|', Types)}{(Required ? " required" : "")}{(Values is null ? "" : $" enum[{string.Join(',', Values.Select(v => $"\"{JsonEncodedText.Encode(v)}\""))}]")}";

    public static Entry Parse(string line)
    {
        var kind = line[..line.IndexOf(' ', StringComparison.Ordinal)];
        if (kind == "route")
            return new Entry(kind, line["route ".Length..], "", [], false, null);

        var enumStart = line.IndexOf(" enum[", StringComparison.Ordinal);
        SortedSet<string>? values = enumStart < 0
            ? null
            : new(JsonDocument.Parse(line[(enumStart + " enum".Length)..]).RootElement.EnumerateArray().Select(v => v.GetString()!), StringComparer.Ordinal);
        var rest = enumStart < 0 ? line : line[..enumStart];
        var colon = rest.LastIndexOf(": ", StringComparison.Ordinal);
        var head = rest[(kind.Length + 1)..colon].Split(' ');
        var tail = rest[(colon + 2)..];
        var required = tail.EndsWith(" required", StringComparison.Ordinal);

        // A type with a format, such as "integer int32", has a space in it
        var types = required ? tail[..^" required".Length] : tail;
        return new Entry(kind, $"{head[0]} {head[1]}", string.Join(' ', head[2..]), new(types.Split('|'), StringComparer.Ordinal), required, values);
    }

    private static string ListOf(SortedSet<string>? values) => values is null ? "any value" : string.Join(',', values);
}

internal partial class Program
{
    [System.Text.RegularExpressions.GeneratedRegex(@"\{[^}]*\}")]
    private static partial System.Text.RegularExpressions.Regex PathParameter();
}

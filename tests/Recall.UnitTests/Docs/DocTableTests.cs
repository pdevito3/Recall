namespace Recall.UnitTests.Docs;

using System.Text.Json;
using System.Text.RegularExpressions;
using Recall.Server.Domain.Recordings;
using Shouldly;

/// <summary>
/// A doc that lists settings, routes, tools, or values of the code must list what the code has: a person or an agent
/// acts on the list, and a stale row sends them to a setting that does nothing or a route that is gone.
/// </summary>
public partial class DocTableTests
{
    // Each value here has no row in docs/troubleshooting.md yet. Remove its line when the row is written; the test fails on a line that is no longer needed.
    private static readonly Dictionary<string, string> ProblemsWithNoTroubleshootingRow = new(StringComparer.Ordinal)
    {
        [nameof(RecordingProblem.ProviderUnavailable)] = "A cloud transcription problem. Its row needs the cause and the fix for the provider.",
        [nameof(RecordingProblem.ProviderRefused)] = "A cloud transcription problem. Its row needs the cause and the fix for the provider.",
        [nameof(RecordingProblem.ProviderBadAnswer)] = "A cloud transcription problem. Its row needs the cause and the fix for the provider.",
        [nameof(RecordingProblem.ProviderKeyUnreadable)] = "A cloud transcription problem. Its row needs the cause and the fix for the provider.",
        [nameof(RecordingProblem.NoAudioReceived)] = "The sweep ends an upload with no slice. Its row needs what a person does then.",
    };

    [Test]
    public void each_setting_that_docs_install_names_is_passed_by_compose()
    {
        // Arrange
        var root = FindRepositoryRoot();
        var install = ProseOf(File.ReadAllText(Path.Combine(root, "docs", "install.md")));
        var compose = File.ReadAllText(Path.Combine(root, "compose.yaml"));

        // Act
        var passed = ComposeEnvironment().Matches(compose).Select(m => m.Groups["name"].Value).ToHashSet(StringComparer.Ordinal);
        var named = SettingsToSet(install).Distinct().Order(StringComparer.Ordinal).ToList();

        // Assert
        named.ShouldNotBeEmpty();
        named.Where(name => !passed.Contains(name))
            .Select(name => $"docs/install.md tells the person to set {name}, but the environment list of the recall service in compose.yaml does not pass it, so a value in .env has no effect. Add \"- {name}\" to that list.")
            .ShouldBeEmpty();
    }

    [Test]
    public void a_setting_in_a_negated_instruction_is_not_one_to_set()
    {
        // Arrange
        const string prose = """
            Set `Transcription__Threads` to 4. Do not set `ConnectionStrings__Recall`, because compose sets it.
            You never need to set `Storage__Root`. If you do not use Keycloak, set `Auth__OpenSignup=true`.
            """;

        // Act
        var named = SettingsToSet(prose);

        // Assert
        named.ShouldBe(["Transcription__Threads", "Auth__OpenSignup"]);
    }

    [Test]
    public void each_route_of_docs_ios_api_changes_is_in_the_openapi_document()
    {
        // Arrange
        var root = FindRepositoryRoot();
        var doc = ProseOf(File.ReadAllText(Path.Combine(root, "docs", "ios-api-changes.md")));
        using var openApi = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Recall.Server", "openapi", "Recall.Server.json")));

        // Act
        var routes = openApi.RootElement.GetProperty("paths").EnumerateObject().Select(p => p.Name).ToList();
        var named = ApiPath().Matches(doc).Select(m => m.Value).Distinct().Order(StringComparer.Ordinal).ToList();

        // Assert
        named.ShouldNotBeEmpty();
        named.Where(path => !routes.Any(route => NamesRoute(path, route)))
            .Select(path => $"docs/ios-api-changes.md names {path}, but Recall.Server/openapi/Recall.Server.json has no such path. Write the route as the Server maps it, or remove the row of a route that is gone.")
            .ShouldBeEmpty();
    }

    [Test]
    public void a_doc_path_names_a_route_by_its_template_or_by_example_values()
    {
        // Arrange
        string[] routes = ["/api/v1/summaries/{period}/{date}", "/api/v1/users/me"];
        string[] named =
        [
            "/api/v1/summaries/{p}/{d}", "/api/v1/summaries/Week/2026-06-01", "/api/v1/users/me",
            "/api/v1/users/{id}", "/api/v1/summary/Week/2026-06-01", "/api/v1/summaries/Week",
        ];

        // Act
        var unknown = named.Where(path => !routes.Any(route => NamesRoute(path, route)));

        // Assert
        unknown.ShouldBe(["/api/v1/users/{id}", "/api/v1/summary/Week/2026-06-01", "/api/v1/summaries/Week"]);
    }

    [Test]
    public void the_tool_table_of_docs_import_lists_each_import_tool_with_its_access()
    {
        // Arrange
        var root = FindRepositoryRoot();
        var table = TableUnder(File.ReadAllText(Path.Combine(root, "docs", "import.md")), "Tool");

        // Act
        var documented = table.Select(row => $"{row[0].Trim('`')} {row[^1]}").Order(StringComparer.Ordinal);
        var tools = RecallImportSkillTests.ImportTools().Select(t => $"{t.Name} {(t.ReadOnly ? "Read" : "Change")}").Order(StringComparer.Ordinal);

        // Assert
        documented.ShouldBe(tools, "The tool table of docs/import.md lists each MCP tool of the import with Read for a ReadOnly tool and Change for each other tool. Make its rows match the [McpServerTool] attributes.");
    }

    [Test]
    public void the_problem_table_of_docs_troubleshooting_lists_each_recording_problem()
    {
        // Arrange
        var root = FindRepositoryRoot();
        var table = TableUnder(File.ReadAllText(Path.Combine(root, "docs", "troubleshooting.md")), "`problem`");

        // Act
        var documented = table.SelectMany(row => row[0].Split(',', StringSplitOptions.TrimEntries)).Select(v => v.Trim('`')).ToHashSet(StringComparer.Ordinal);
        // None is the value of a Recording with no problem, so it has no row.
        var problems = Enum.GetNames<RecordingProblem>().Where(p => p != nameof(RecordingProblem.None)).ToList();

        // Assert
        documented.Where(v => !problems.Contains(v))
            .Select(v => $"docs/troubleshooting.md has a row for the problem {v}, but RecordingProblem has no such value. Use the name of the value, or remove the row.")
            .Concat(problems.Where(p => !documented.Contains(p) && !ProblemsWithNoTroubleshootingRow.ContainsKey(p))
                .Select(p => $"RecordingProblem.{p} has no row in the problem table of docs/troubleshooting.md. Add a row with its cause and what to do."))
            .Concat(ProblemsWithNoTroubleshootingRow.Keys.Where(documented.Contains)
                .Select(p => $"{p} has a row in docs/troubleshooting.md now. Remove it from ProblemsWithNoTroubleshootingRow."))
            .ShouldBeEmpty();
    }

    [Test]
    public void a_table_row_keeps_an_escaped_bar_in_its_cell()
    {
        // Arrange
        const string markdown = """
            | Tool | Access |
            |---|---|
            | `read \| write` | Change |
            | `list` | Read |
            """;

        // Act
        var rows = TableUnder(markdown, "Tool").Select(row => string.Join(" ; ", row));

        // Assert
        rows.ShouldBe(["`read | write` ; Change", "`list` ; Read"]);
    }

    // The settings that the prose tells the person to set. "Do not set `X`" or "You never need to set `X`" does not.
    private static List<string> SettingsToSet(string prose) =>
        Setting().Matches(prose)
            .Where(m => !NegatedInstruction().IsMatch(prose[..m.Index]))
            .Select(m => m.Groups["name"].Value)
            .ToList();

    // A path of a doc names a route when each segment is the same, or when the route has a parameter there. Thus an
    // example such as /summaries/Week/2026-06-01 names /summaries/{period}/{date}, but a {name} of the doc must be a
    // parameter of the route.
    private static bool NamesRoute(string path, string route)
    {
        var segments = path.Split('/');
        var routeSegments = route.Split('/');
        return segments.Length == routeSegments.Length
            && segments.Zip(routeSegments).All(s => PathParameter().IsMatch(s.Second) || (!PathParameter().IsMatch(s.First) && s.First == s.Second));
    }

    // The rows of the first table whose first header cell is the given text.
    private static List<List<string>> TableUnder(string markdown, string firstHeader)
    {
        var rows = new List<List<string>>();
        var found = false;
        foreach (var line in ProseOf(markdown).Split('\n').Select(l => l.Trim()))
        {
            if (!line.StartsWith('|'))
            {
                if (found)
                    break;
                continue;
            }

            var cells = MarkdownTable.CellsOf(line);
            if (!found)
                found = cells[0] == firstHeader;
            else if (!cells.All(c => c.Trim(':').All(ch => ch == '-')))
                rows.Add(cells);
        }

        found.ShouldBeTrue($"The doc has a table whose first column is {firstHeader}.");
        return rows;
    }

    // The text outside code blocks, so that a sample of another file is not read as a claim of this one.
    private static string ProseOf(string markdown) => CodeBlock().Replace(markdown.ReplaceLineEndings("\n"), "");

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Recall.slnx")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new InvalidOperationException("Could not find Recall.slnx above the test output directory.");
    }

    [GeneratedRegex(@"^\s*(```|~~~).*?^\s*\1[^\n]*$", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex CodeBlock();

    // A whole setting such as `Transcription__Threads`, not a prefix such as `Auth__Providers__0__`.
    [GeneratedRegex(@"`(?<name>[A-Z][A-Za-z0-9]*(?:__[A-Za-z0-9]+)+)(?:=[^`]*)?`")]
    private static partial Regex Setting();

    // The words just before a setting that make the instruction a negation, such as "do not set " or "never need to set ".
    // The words hold no punctuation, so the match stays in the sentence of the setting.
    [GeneratedRegex(@"\b(?:do not|don't|never|must not|need not|should not)\s+(?:\w+\s+){0,3}$", RegexOptions.IgnoreCase | RegexOptions.RightToLeft)]
    private static partial Regex NegatedInstruction();

    [GeneratedRegex(@"^\s+-\s+(?<name>[A-Za-z][A-Za-z0-9_]*)\s*$", RegexOptions.Multiline)]
    private static partial Regex ComposeEnvironment();

    [GeneratedRegex(@"/api/v1/[A-Za-z0-9/{}_.-]*[A-Za-z0-9}]")]
    private static partial Regex ApiPath();

    [GeneratedRegex(@"^\{[^}]*\}$")]
    private static partial Regex PathParameter();
}

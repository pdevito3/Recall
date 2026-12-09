namespace Recall.UnitTests.Docs;

using System.Diagnostics;
using System.Reflection;
using System.Text.RegularExpressions;
using Shouldly;

/// <summary>
/// Each spec in <c>docs/specs/</c> keeps the shape of <c>docs/specs/TEMPLATE.md</c>: the eight numbered sections in
/// order, one prefix for its rule IDs, an "Enforced by" cell that names code that exists, and a message that the code
/// gives word for word. A rule marked <c>(later)</c> has no code yet, so its cells are not checked.
/// </summary>
public partial class SpecShapeTests
{
    // Each spec here has a known fault. Remove its line when the spec is fixed; the test fails on a line that is no longer needed.
    private static readonly Dictionary<string, string> SpecsWithMissingSections = new(StringComparer.Ordinal)
    {
        ["docs/specs/life-details.md"] = "It stops after the Rules. Sections 4 to 8 need the permissions, endpoints, messages, and zones of Life details.",
        ["docs/specs/recordings.md"] = "It has '4. Rejected rows' and stops there. Sections 4 to 8 need the permissions, endpoints, messages, and zones of Recordings.",
        ["docs/specs/sessions.md"] = "It stops after the Rules. Sections 4 to 8 need the permissions, endpoints, messages, and zones of Sessions.",
    };

    private static readonly Dictionary<string, string> SpecsWithTwoPrefixes = new(StringComparer.Ordinal)
    {
        ["docs/specs/user-invites.md"] = "The UM rules of the users page share the spec with the INV rules, and TEMPLATE.md forbids a change of a rule ID.",
    };

    [Test]
    public void a_spec_with_a_missing_section_an_empty_section_or_two_prefixes_is_listed()
    {
        // Arrange
        const string spec = """
            # Spec: Work orders

            ## 1. Scope

            Work orders.

            ## 2. Entities and states

            ## 3. Rules

            | ID | Rule | Enforced by | Backstop |
            |---|---|---|---|
            | WO-1 | A work order has a title. | `WorkOrder.Create` | |
            | R-2 | A work order closes. | `WorkOrder.Close` | |

            ## 4. Rejected rows

            None.
            """;

        // Act
        var faults = ShapeFaultsOf("docs/specs/work-orders.md", spec, ["1. Scope", "2. Entities and states", "3. Rules", "4. Permissions"]);

        // Assert
        faults.ShouldBe([
            """docs/specs/work-orders.md has the sections "1. Scope", "2. Entities and states", "3. Rules", "4. Rejected rows". Use the sections of docs/specs/TEMPLATE.md in this order: "1. Scope", "2. Entities and states", "3. Rules", "4. Permissions". Put other content under an H3 in one of them.""",
            """docs/specs/work-orders.md has nothing under "## 2. Entities and states". Fill it, or write "None" so that a reader knows that you did not forget it.""",
            """docs/specs/work-orders.md has the rule ID prefixes R, WO. Use one prefix for each spec, so that two specs cannot give the same ID.""",
        ]);
    }

    [Test]
    public void an_enforced_by_symbol_or_a_message_that_the_code_does_not_have_is_listed()
    {
        // Arrange
        const string spec = """
            ## 3. Rules

            | ID | Rule | Enforced by | Backstop |
            |---|---|---|---|
            | WO-1 | A work order has a title. | `WorkOrder.Create()`, `WorkOrderCard`, `work_orders.title`, `OrderRules.Check` | |
            | WO-2 | A work order closes \| ends. | `WorkOrder.Shut(order)`, `OrderGone`, `[Sensitive]`, `frontend/src/gone.ts`, `OrderRules.Waive` | |
            | WO-3 (later) | A work order opens again. | `WorkOrder.Reopen` | |

            ## 6. Messages

            | Rule | Status | Message |
            |---|---|---|
            | WO-1 | 422 | Give the work order a title of 1 to 200 characters. |
            | WO-2 | 409 | The order {title} is closed. The type is `urn:closed`. |
            | WO-2 | 409 | This work order is gone. |
            | WO-3 | 409 | This work order cannot open again. |
            | WO-2 | 409 | `WorkOrder.GoneMessage`, as for WO-1 |
            """;
        var index = new CodeIndex(
            new Dictionary<string, HashSet<string>> { ["WorkOrder"] = ["Create", "Close"], ["SensitiveAttribute"] = [] },
            ["WorkOrderCard"],
            [
                """
                public static readonly string TitleMessage = $"Give the work order a title of 1 to {MaxTitle} characters.";
                throw new ConflictException($"The order {order.Title} is closed.");
                // the column is work_orders.title
                """,
                "static class OrderRules { public static void Check() { } }",
                "// Waive",
            ],
            file => file == "frontend/src/card.ts");

        // Act
        var faults = CodeFaultsOf("docs/specs/work-orders.md", spec, index);

        // Assert
        faults.ShouldBe([
            "WO-2 of docs/specs/work-orders.md is enforced by `WorkOrder.Shut(order)`, but the code of the repo has no such type, member, name, or file. Name the code that refuses the change as it is now, or mark the rule (later).",
            "WO-2 of docs/specs/work-orders.md is enforced by `OrderGone`, but the code of the repo has no such type, member, name, or file. Name the code that refuses the change as it is now, or mark the rule (later).",
            "WO-2 of docs/specs/work-orders.md is enforced by `frontend/src/gone.ts`, but the code of the repo has no such type, member, name, or file. Name the code that refuses the change as it is now, or mark the rule (later).",
            "WO-2 of docs/specs/work-orders.md is enforced by `OrderRules.Waive`, but the code of the repo has no such type, member, name, or file. Name the code that refuses the change as it is now, or mark the rule (later).",
            "The message of WO-2 in docs/specs/work-orders.md is not a string in the code of the repo: \"This work order is gone.\". Copy the text that the code gives, with {name} for each value that it fills in.",
            "The message of WO-2 in docs/specs/work-orders.md is enforced by `WorkOrder.GoneMessage`, but the code of the repo has no such type, member, name, or file. Name the code that refuses the change as it is now, or mark the rule (later).",
        ]);
    }

    [Test]
    public void each_spec_has_the_sections_of_the_template_and_one_rule_prefix()
    {
        // Arrange
        var root = FindRepositoryRoot();
        var template = TemplateSections(File.ReadAllText(Path.Combine(root, "docs", "specs", "TEMPLATE.md")));

        // Act
        var faults = Specs(root).ToDictionary(spec => spec, spec => ShapeFaultsOf(spec, File.ReadAllText(Path.Combine(root, spec)), template));

        // Assert
        template.Count.ShouldBe(8);
        faults.Where(f => !SpecsWithMissingSections.ContainsKey(f.Key) && !SpecsWithTwoPrefixes.ContainsKey(f.Key))
            .SelectMany(f => f.Value).ShouldBeEmpty();
        StaleAllowLines(faults, SpecsWithMissingSections, "has the sections", "has nothing under")
            .Concat(StaleAllowLines(faults, SpecsWithTwoPrefixes, "has the rule ID prefixes"))
            .ShouldBeEmpty();
    }

    [Test]
    public void each_enforced_by_symbol_and_each_message_of_a_spec_is_in_the_code()
    {
        // Arrange
        var root = FindRepositoryRoot();
        var index = CodeIndex.Of(root);

        // Act
        var faults = Specs(root).SelectMany(spec => CodeFaultsOf(spec, File.ReadAllText(Path.Combine(root, spec)), index));

        // Assert
        faults.ShouldBeEmpty();
    }

    private static List<string> ShapeFaultsOf(string spec, string markdown, IReadOnlyList<string> template)
    {
        var faults = new List<string>();
        var sections = SectionsOf(markdown);
        var titles = sections.Select(s => s.Title).ToList();
        if (!titles.SequenceEqual(template))
            faults.Add($"""{spec} has the sections {Quoted(titles)}. Use the sections of docs/specs/TEMPLATE.md in this order: {Quoted(template)}. Put other content under an H3 in one of them.""");

        foreach (var section in sections.Where(s => string.IsNullOrWhiteSpace(s.Body)))
            faults.Add($"""{spec} has nothing under "## {section.Title}". Fill it, or write "None" so that a reader knows that you did not forget it.""");

        var prefixes = SpecRules.Read(spec, markdown).Rules.Select(r => r.Id[..r.Id.LastIndexOf('-')]).Distinct().Order(StringComparer.Ordinal).ToList();
        if (prefixes.Count > 1)
            faults.Add($"{spec} has the rule ID prefixes {string.Join(", ", prefixes)}. Use one prefix for each spec, so that two specs cannot give the same ID.");

        return faults;
    }

    private static List<string> CodeFaultsOf(string spec, string markdown, CodeIndex index)
    {
        var faults = new List<string>();
        var later = SpecRules.Read(spec, markdown).Rules.Where(r => r.Later).Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var table in TablesOf(markdown))
        {
            var enforcedBy = table.Header.IndexOf("Enforced by");
            if (table.Header[0] == "ID" && enforcedBy >= 0)
            {
                foreach (var row in table.Rows.Where(r => r.Count > enforcedBy))
                {
                    if (row[0].Contains("(later)", StringComparison.Ordinal))
                        continue;
                    var id = row[0];
                    faults.AddRange(Symbols(row[enforcedBy]).Where(s => !index.Resolves(s)).Select(s => EnforcedByFault($"{id} of {spec}", s)));
                }
            }

            var message = table.Header.IndexOf("Message");
            var rule = table.Header.IndexOf("Rule");
            if (message < 0 || rule < 0)
                continue;

            foreach (var row in table.Rows.Where(r => r.Count > message))
            {
                var ids = row[rule].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                if (ids.All(later.Contains))
                    continue;

                var text = MessageText(row[message]);
                if (text.Length == 0)
                    faults.AddRange(Symbols(row[message]).Where(s => !index.Resolves(s)).Select(s => EnforcedByFault($"The message of {ids[0]} in {spec}", s)));
                else if (!index.HasMessage(text))
                    faults.Add($"The message of {ids[0]} in {spec} is not a string in the code of the repo: \"{text}\". Copy the text that the code gives, with {{name}} for each value that it fills in.");
            }
        }

        return faults;
    }

    private static string EnforcedByFault(string where, string symbol) =>
        $"{where} is enforced by `{symbol}`, but the code of the repo has no such type, member, name, or file. Name the code that refuses the change as it is now, or mark the rule (later).";

    // The text of a message cell up to its first sentence with code in it, such as "The problem type is `urn:...`."
    private static string MessageText(string cell) =>
        string.Join(' ', Sentence().Split(cell).TakeWhile(s => !s.Contains('`', StringComparison.Ordinal))).Trim();

    private static IEnumerable<string> Symbols(string cell) => CodeSpan().Matches(cell).Select(m => m.Groups[1].Value);

    private static IEnumerable<string> StaleAllowLines(Dictionary<string, List<string>> faults, Dictionary<string, string> allowed, params string[] kinds) =>
        allowed.Keys.Where(spec => !faults.TryGetValue(spec, out var found) || !found.Any(f => kinds.Any(k => f.Contains(k, StringComparison.Ordinal))))
            .Select(spec => $"{spec} is on an allow list of SpecShapeTests, but it no longer has that fault. Remove its line.");

    private static List<string> TemplateSections(string markdown) => SectionsOf(markdown).Select(s => s.Title).ToList();

    private static List<(string Title, string Body)> SectionsOf(string markdown)
    {
        var sections = new List<(string Title, List<string> Body)>();
        foreach (var line in ProseLines(markdown))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
                sections.Add((line[3..].Trim(), []));
            else if (line.StartsWith("# ", StringComparison.Ordinal))
                continue;
            else if (sections.Count > 0)
                sections[^1].Body.Add(line);
        }

        return sections.Select(s => (s.Title, string.Join('\n', s.Body))).ToList();
    }

    private static List<(List<string> Header, List<List<string>> Rows)> TablesOf(string markdown)
    {
        var tables = new List<(List<string> Header, List<List<string>> Rows)>();
        var inTable = false;
        foreach (var line in ProseLines(markdown).Select(l => l.Trim()))
        {
            if (!line.StartsWith('|'))
            {
                inTable = false;
                continue;
            }

            var cells = MarkdownTable.CellsOf(line);
            if (!inTable)
            {
                tables.Add((cells, []));
                inTable = true;
            }
            else if (!cells.All(c => SeparatorCell().IsMatch(c)))
            {
                tables[^1].Rows.Add(cells);
            }
        }

        return tables;
    }

    // The lines outside code fences, so that a sample in a code block is not a heading or a table.
    private static List<string> ProseLines(string markdown)
    {
        var inFence = false;
        return markdown.ReplaceLineEndings("\n").Split('\n').Select(line =>
        {
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                inFence = !inFence;
                return "";
            }

            return inFence ? "" : line;
        }).ToList();
    }

    private static string Quoted(IEnumerable<string> values) => string.Join(", ", values.Select(v => $"\"{v}\""));

    private static IEnumerable<string> Specs(string root) =>
        Directory.EnumerateFiles(Path.Combine(root, "docs", "specs"), "*.md", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
            .Where(f => f != "docs/specs/TEMPLATE.md")
            .Order(StringComparer.Ordinal);

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Recall.slnx")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new InvalidOperationException("Could not find Recall.slnx above the test output directory.");
    }

    /// <summary>
    /// The names that a spec can point to: each type of the Recall assemblies of this test run with its members, each
    /// identifier and the text of each source file that git tracks, and the files that git tracks.
    /// </summary>
    private sealed partial record CodeIndex(
        Dictionary<string, HashSet<string>> MembersOfType,
        HashSet<string> Words,
        IReadOnlyList<string> Sources,
        Func<string, bool> FileExists)
    {
        private static readonly string[] SourceExtensions = [".cs", ".ts", ".tsx", ".mjs"];

        public static CodeIndex Of(string root)
        {
            var members = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            var assemblies = Directory.EnumerateFiles(AppContext.BaseDirectory, "Recall.*.dll")
                .Select(dll => Assembly.Load(new AssemblyName(Path.GetFileNameWithoutExtension(dll))));
            foreach (var type in assemblies.SelectMany(assembly => assembly.GetTypes()))
            {
                var name = type.Name.Split('`')[0];
                if (!members.TryGetValue(name, out var set))
                    members[name] = set = new HashSet<string>(StringComparer.Ordinal);
                set.UnionWith(type.GetMembers(all).Select(m => m.Name.Split('`')[0]));
            }

            var files = RepoFiles(root);
            var sources = files
                .Where(f => SourceExtensions.Any(extension => f.EndsWith(extension, StringComparison.Ordinal)))
                .Select(f => File.ReadAllText(Path.Combine(root, f)))
                .ToList();
            var words = sources.SelectMany(text => Identifier().Matches(text).Select(m => m.Value)).ToHashSet(StringComparer.Ordinal);

            return new CodeIndex(members, words, sources,
                file => files.Contains(file) || files.Any(f => f.EndsWith($"/{file}", StringComparison.Ordinal)));
        }

        private static List<string> RepoFiles(string root)
        {
            using var git = Process.Start(new ProcessStartInfo("git", ["-C", root, "ls-files", "-z", "--cached", "--others", "--exclude-standard"])
                { RedirectStandardOutput = true }).ShouldNotBeNull();
            var files = git.StandardOutput.ReadToEnd().Split('\0', StringSplitOptions.RemoveEmptyEntries)
                .Where(f => File.Exists(Path.Combine(root, f)))
                .ToList();
            git.WaitForExit();
            git.ExitCode.ShouldBe(0, "git ls-files failed, so the test cannot list the code of the repo");
            return files;
        }

        public bool Resolves(string symbol)
        {
            symbol = CallArguments().Replace(symbol, "");
            if (Attribute().Match(symbol) is { Success: true } attribute)
                return MembersOfType.ContainsKey(attribute.Groups[1].Value + "Attribute") || MembersOfType.ContainsKey(attribute.Groups[1].Value);

            if (symbol.Contains('/', StringComparison.Ordinal) || FileName().IsMatch(symbol))
                return FileExists(symbol);

            if (!DottedName().IsMatch(symbol))
                return Sources.Any(text => text.Contains(symbol, StringComparison.Ordinal));

            var parts = symbol.Split('.');
            if (MembersOfType.TryGetValue(parts[0], out var members))
                return parts.Length == 1 || members.Contains(parts[1]);

            if (parts.Length > 1 && parts[0].All(c => char.IsLower(c) || c == '_'))
                return HasWord(symbol);

            if (parts.Length > 1)
                return Sources.Any(text => text.Contains(parts[1], StringComparison.Ordinal)
                    && Regex.IsMatch(text, $@"\b(?:class|record|struct|interface|enum)\s+{parts[0]}\b")
                    && Regex.IsMatch(text, $@"\b{parts[1]}\b"));

            return Words.Contains(symbol)
                || MembersOfType.Values.Any(m => m.Contains(symbol))
                || (char.IsLower(symbol[0]) && HasWord(symbol));
        }

        // A {name} in the spec stands for a value; a number in the spec can be a value that the code fills in.
        public bool HasMessage(string message)
        {
            var parts = MessagePart().Matches(message);
            var pattern = string.Concat(parts.Select(m =>
                m.Groups["hole"].Success ? @"[^\n]+?"
                : m.Groups["number"].Success ? $@"(?:{Regex.Escape(m.Value)}|\{{[^}}\n]*\}})"
                : Regex.Escape(m.Value)));
            var longestText = parts.Where(m => m.Groups["text"].Success).Select(m => m.Value).MaxBy(text => text.Length) ?? "";
            return Matches(longestText, pattern);
        }

        private bool HasWord(string word) => Matches(word, $@"\b{Regex.Escape(word)}\b");

        private bool Matches(string textInEachMatch, string pattern) =>
            Sources.Any(text => text.Contains(textInEachMatch, StringComparison.Ordinal) && Regex.IsMatch(text, pattern));

        [GeneratedRegex(@"\b[A-Za-z_$][\w$]*\b")]
        private static partial Regex Identifier();

        [GeneratedRegex(@"\([^()]*\)$")]
        private static partial Regex CallArguments();

        [GeneratedRegex(@"^\[(\w+)\]$")]
        private static partial Regex Attribute();

        [GeneratedRegex(@"^[\w-]+\.(?:ts|tsx|md|cs|mjs|json)$")]
        private static partial Regex FileName();

        [GeneratedRegex(@"^[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*$")]
        private static partial Regex DottedName();

        [GeneratedRegex(@"(?<hole>\{[^}]*\})|(?<number>\d[\d,]*\d|\d)|(?<text>[^{\d]+|.)")]
        private static partial Regex MessagePart();
    }

    [GeneratedRegex(@"`([^`]+)`")]
    private static partial Regex CodeSpan();

    [GeneratedRegex(@"(?<=\.)\s+")]
    private static partial Regex Sentence();

    [GeneratedRegex(@"^:?-+:?$")]
    private static partial Regex SeparatorCell();
}

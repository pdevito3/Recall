namespace Recall.UnitTests.Docs;

using System.Text.RegularExpressions;
using Shouldly;

/// <summary>
/// The feature map of <c>.agents/skills/verify-recall/features/</c> keeps the feature entry contract of its README: each
/// feature file has an H1, a paragraph, and four H2 sections in order, the README links it, and it has a recipe.
/// </summary>
public partial class VerifyFeatureMapTests
{
    private static readonly string[] Sections = ["Sub-features", "How to get to it (user POV)", "Driving it with browse.mjs", "Gotchas"];

    [Test]
    public void a_feature_file_with_a_wrong_section_or_no_preconditions_is_listed()
    {
        // Arrange
        const string markdown = """
            # Job dashboard

            The Owner opens the console.

            ## Sub-features

            ## How to get to it (user POV)

            ## Driving it with browse.mjs

            Run:

            ```bash
            # a comment is not a heading
            ```

            ## Proof
            """;

        // Act
        var faults = ShapeFaultsOf("job-dashboard.md", markdown);

        // Assert
        faults.ShouldBe([
            """features/job-dashboard.md: the H2 sections are "Sub-features", "How to get to it (user POV)", "Driving it with browse.mjs", "Proof". Use exactly "## Sub-features", "## How to get to it (user POV)", "## Driving it with browse.mjs", "## Gotchas" in this order. Put other content under H3 in one of them.""",
            """features/job-dashboard.md: the first line under "## Driving it with browse.mjs" is "Run:". Start the section with "Preconditions:" and the state that the recipe needs.""",
        ]);
    }

    [Test]
    public void a_feature_file_with_no_title_or_no_paragraph_is_listed()
    {
        // Arrange
        const string markdown = """
            Intro

            # Mic

            ## Sub-features
            """;

        // Act
        var faults = ShapeFaultsOf("mic.md", markdown);

        // Assert
        faults.ShouldContain("""features/mic.md: the first line must be the H1 title. Start the file with "# <feature name>", as the feature entry contract of features/README.md says.""");
        faults.ShouldContain("""features/mic.md: put one paragraph about the user-visible behavior between the H1 and "## Sub-features".""");
    }

    [Test]
    public void each_feature_file_has_an_h1_a_paragraph_and_the_four_h2_sections_in_order()
    {
        // Arrange
        var featuresDir = Path.Combine(SkillDir(), "features");

        // Act
        var faults = FeatureFiles().SelectMany(file => ShapeFaultsOf(file, File.ReadAllText(Path.Combine(featuresDir, file))));

        // Assert
        faults.ShouldBeEmpty();
    }

    [Test]
    public void the_readme_links_each_feature_file_and_each_link_names_a_feature_file()
    {
        // Arrange
        var readme = File.ReadAllText(Path.Combine(SkillDir(), "features", "README.md"));
        var features = FeatureFiles();

        // Act
        var linked = FeatureLink().Matches(readme).Select(m => m.Groups["file"].Value).Where(f => f != "README.md").ToHashSet(StringComparer.Ordinal);

        // Assert
        features.Where(f => !linked.Contains(f))
            .Select(f => $"features/{f} is not in the index. Add \"- [<title>](./{f}) covers ...\" to the Features list of features/README.md.")
            .Concat(linked.Where(f => !features.Contains(f)).Order(StringComparer.Ordinal)
                .Select(f => $"features/README.md links ./{f}, but features/{f} does not exist. Correct the link or add the feature file."))
            .ShouldBeEmpty();
    }

    [Test]
    public void each_feature_file_has_a_recipe_at_the_same_path_and_each_recipe_has_a_feature_file()
    {
        // Arrange
        var features = FeatureFiles();
        var recipes = FilesUnder(Path.Combine(SkillDir(), "recipes"), "*.mjs");

        // Act
        var faults = features.Where(f => !recipes.Contains(Path.ChangeExtension(f, ".mjs")))
            .Select(f => $"features/{f} has no recipe. Add recipes/{Path.ChangeExtension(f, ".mjs")} that drives the entry points of the feature file.")
            .Concat(recipes.Where(r => !features.Contains(Path.ChangeExtension(r, ".md")))
                .Select(r => $"recipes/{r} has no feature file. Add features/{Path.ChangeExtension(r, ".md")} with the four sections of the feature entry contract, or move the recipe to the path of its feature file."));

        // Assert
        faults.ShouldBeEmpty();
    }

    private static List<string> ShapeFaultsOf(string file, string markdown)
    {
        var faults = new List<string>();
        var lines = ProseLines(markdown);
        var headings = lines.Select((line, index) => (line, index)).Where(h => Heading().IsMatch(h.line)).ToList();

        if (!Title().IsMatch(lines[0]))
            faults.Add($"""features/{file}: the first line must be the H1 title. Start the file with "# <feature name>", as the feature entry contract of features/README.md says.""");

        var firstText = lines.Skip(1).FirstOrDefault(line => line.Trim().Length > 0 && !line.StartsWith("<!--", StringComparison.Ordinal));
        if (firstText is null || firstText.StartsWith('#'))
            faults.Add($"""features/{file}: put one paragraph about the user-visible behavior between the H1 and "## {Sections[0]}".""");

        var h1Count = headings.Count(h => h.line.StartsWith("# ", StringComparison.Ordinal));
        if (h1Count != 1)
            faults.Add($"features/{file}: has {h1Count} H1 headings. Keep only the H1 title on the first line.");

        var h2s = headings.Where(h => h.line.StartsWith("## ", StringComparison.Ordinal)).Select(h => h.line[3..].Trim()).ToList();
        if (!h2s.SequenceEqual(Sections))
            faults.Add($"""features/{file}: the H2 sections are {Quoted(h2s)}. Use exactly {string.Join(", ", Sections.Select(s => $"\"## {s}\""))} in this order. Put other content under H3 in one of them.""");

        var driving = headings.FirstOrDefault(h => h.line == $"## {Sections[2]}");
        if (driving.line is not null)
        {
            var drivingFirst = lines.Skip(driving.index + 1).FirstOrDefault(line => line.Trim().Length > 0);
            if (drivingFirst is null || !drivingFirst.StartsWith("Preconditions:", StringComparison.Ordinal))
                faults.Add($"""features/{file}: the first line under "## {Sections[2]}" is "{drivingFirst}". Start the section with "Preconditions:" and the state that the recipe needs.""");
        }

        return faults;
    }

    // The lines outside code fences, so that a `#` comment in a sample is not a heading.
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

    private static List<string> FeatureFiles() =>
        FilesUnder(Path.Combine(SkillDir(), "features"), "*.md").Where(f => f != "README.md").ToList();

    private static List<string> FilesUnder(string dir, string pattern) =>
        Directory.EnumerateFiles(dir, pattern, SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();

    private static string SkillDir() => Path.Combine(FindRepositoryRoot(), ".agents", "skills", "verify-recall");

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Recall.slnx")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new InvalidOperationException("Could not find Recall.slnx above the test output directory.");
    }

    [GeneratedRegex(@"^#{1,6} ")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^# \S")]
    private static partial Regex Title();

    [GeneratedRegex(@"\]\(\./(?<file>[^)#]+\.md)\)")]
    private static partial Regex FeatureLink();
}

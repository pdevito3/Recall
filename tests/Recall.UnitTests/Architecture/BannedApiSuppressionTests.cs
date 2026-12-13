namespace Recall.UnitTests.Architecture;

using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Shouldly;

/// <summary>
/// <c>Recall.Server/BannedSymbols.txt</c> bans the APIs that write without the save, so without an audit
/// entry (RS0030), and the two-argument <c>Like</c>, which has no escape character. Code that writes a <c>[NotAudited]</c>
/// table with one of them suppresses RS0030. It also bans
/// the run-time regex and reflection APIs that a source generator replaces. A startup scan or a per-type cache suppresses
/// RS0030 for them (see <c>docs/backend/source-generators.md</c>). This test pins the files that can suppress it, so each
/// new suppression changes this list and gets a review. A suppression of a reflection or JSON ban names its kind, and
/// each suppression of the user message analyzer (FSTMSG001) gives its reason.
/// </summary>
public partial class BannedApiSuppressionTests
{
    private static readonly string[] ReflectionKinds = ["Startup scan.", "Per-type cache.", "OpenAPI transformer.", "A test."];

    private static readonly string[] ReflectionTypes =
    [
        "System.Activator", "System.Attribute", "System.Type", "System.Reflection.", "System.Text.Json.JsonSerializer",
    ];

    private static readonly string[] FilesThatSuppressTheBan =
    [
        "Recall.Server/Auth/SessionStore.cs",
        "Recall.Server/Databases/Sqlite/SqliteFile.cs",
        "Recall.Server/Databases/Sqlite/WalScrub.cs",
        "Recall.Server/Databases/Sqlite/SqliteWriterLine.cs",
        "Recall.Server/Databases/Auditing/AuditVocabulary.cs",
        "Recall.Server/Resources/Entrypoints/Http/ApiVersions.cs",
        "Recall.Server/Resources/Entrypoints/Http/EndpointDiscovery.cs",
        "Recall.Server/Resources/RequestValidationBehavior.cs",
        "Recall.Server/Databases/AppDbContext.cs",
        "Recall.Server/Databases/TenantQueryFilterExtension.cs",
        "Recall.Server/Domain/Agents/Features/AddAgent/AddAgent.cs",
        "Recall.Server/Domain/Tenants/TenantScope.cs",
        "Recall.Server/Domain/TimeZones/TimeZoneId.cs",
        "Recall.Server/Domain/ImportBatches/ImportStartTime.cs",
        "Recall.Server/Resources/QueryKitInputExtensions.cs",
        "Recall.Server/Domain/Users/Features/AddUser/AddUser.cs",
        "Recall.Server/Databases/Auditing/AuditValues.cs",
        "Recall.Server/Databases/DomainEventDispatcher.cs",
        "Recall.Server/Databases/QueryableExtensions.cs",
        "Recall.Server/Databases/TenantOwnedRows.cs",
        "Recall.Server/Domain/AuditEntries/AuditAction.cs",
        "Recall.Server/Resources/Entrypoints/Http/OpenApi/FixedNamesTransformer.cs",
        "Recall.Server/Resources/Entrypoints/Http/OpenApi/SwaggerExtension.cs",
        "Recall.Server/Resources/Entrypoints/Http/OpenApi/SchemaLimitsTransformer.cs",
        "Recall.Server/Resources/SchemaMaxLengthAttribute.cs",
        "Recall.Server/Resources/SchemaMaximumAttribute.cs",
        "Recall.Server/Resources/SchemaMinimumAttribute.cs",
    ];

    private static readonly string[] SettingsExtensions = [".cs", ".csproj", ".props", ".editorconfig", ".globalconfig"];

    [Test]
    public void only_the_reviewed_files_suppress_a_banned_api()
    {
        // Arrange
        var root = FindRepositoryRoot();
        var files = Directory.EnumerateFiles(Path.Combine(root, "Recall.Server"), "*", SearchOption.AllDirectories)
            .Concat([Path.Combine(root, ".editorconfig"), Path.Combine(root, "Directory.Build.props")])
            .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
            .Where(file => SettingsExtensions.Contains(Path.GetExtension(file)))
            .Where(file => !file.Split('/').Intersect(["bin", "obj"]).Any());

        // Act
        var suppressing = files
            .Where(file => File.ReadAllText(Path.Combine(root, file)).Contains("RS0030", StringComparison.Ordinal))
            .ToList();

        // Assert
        suppressing.ShouldBe(FilesThatSuppressTheBan, ignoreOrder: true);
    }

    [Test]
    public void each_suppression_of_a_reflection_ban_names_its_kind()
    {
        // Arrange
        var root = FindRepositoryRoot();
        var reflectionMethods = ReflectionMethodNames(root);

        // Act
        var wrong = ServerSources(root)
            .SelectMany(file => Rs0030Suppressions(root, file))
            .Where(suppression => suppression.Member.DescendantNodes().OfType<SimpleNameSyntax>()
                .Any(name => reflectionMethods.Contains(name.Identifier.ValueText)))
            .Where(suppression => suppression.Justification is not { } justification
                || !ReflectionKinds.Any(kind => justification.StartsWith(kind, StringComparison.Ordinal)))
            .Select(suppression => $"{suppression.File}: {suppression.Justification ?? "(no justification)"}")
            .ToList();

        // Assert
        wrong.ShouldBeEmpty("A suppression of a reflection or JSON ban starts its justification with its kind: "
            + string.Join(", ", ReflectionKinds.Select(kind => $"'{kind}'")) + " See docs/backend/source-generators.md. "
            + "If no kind fits, use a source generator instead.");
    }

    [Test]
    public void the_server_suppresses_a_banned_api_only_with_a_justification()
    {
        // Arrange
        var root = FindRepositoryRoot();

        // Act
        var pragmas = ServerSources(root)
            .Where(file => Rs0030Pragma().IsMatch(File.ReadAllText(Path.Combine(root, file))))
            .ToList();

        // Assert
        pragmas.ShouldBeEmpty("""
            Suppress RS0030 with [SuppressMessage("ApiDesign", "RS0030:Do not use banned APIs", Justification = "...")] on the member, not with #pragma, so that the justification is checked.
            """);
    }

    [Test]
    public void each_suppression_of_the_user_message_analyzer_gives_its_reason()
    {
        // Arrange
        var root = FindRepositoryRoot();
        var sources = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
            .Where(file => !file.Split('/').Intersect(["bin", "obj", "node_modules"]).Any());

        // Act
        var wrong = new List<string>();
        foreach (var file in sources)
        {
            var lines = File.ReadAllLines(Path.Combine(root, file));
            for (var i = 0; i < lines.Length; i++)
            {
                if (Fstmsg001Pragma().IsMatch(lines[i]) && (i == 0 || !IsReason(lines[i - 1])))
                    wrong.Add($"{file}:{i + 1}");
            }
        }

        // Assert
        wrong.ShouldBeEmpty("Put a comment on the line above each '#pragma warning disable FSTMSG001' that says why the "
            + "text is a code and not a message for the screen. See docs/messages.md.");
    }

    private static bool IsReason(string line)
        => line.TrimStart() is var text && text.StartsWith("//", StringComparison.Ordinal) && !text.StartsWith("///", StringComparison.Ordinal);

    private static HashSet<string> ReflectionMethodNames(string root)
        => File.ReadLines(Path.Combine(root, "Recall.Server", "BannedSymbols.txt"))
            .Where(line => line.StartsWith("M:", StringComparison.Ordinal))
            .Select(line => line[2..].Split(';')[0].Split('(')[0].Split("``")[0])
            .Where(member => ReflectionTypes.Any(type => member.StartsWith(type, StringComparison.Ordinal)))
            .Select(member => member[(member.LastIndexOf('.') + 1)..])
            .Where(name => name != "#ctor")
            .ToHashSet(StringComparer.Ordinal);

    private static IEnumerable<string> ServerSources(string root)
        => Directory.EnumerateFiles(Path.Combine(root, "Recall.Server"), "*.cs", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
            .Where(file => !file.Split('/').Intersect(["bin", "obj"]).Any());

    private static IEnumerable<Rs0030Suppression> Rs0030Suppressions(string root, string file)
        => CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, file))).GetRoot()
            .DescendantNodes()
            .OfType<AttributeSyntax>()
            .Where(attribute => attribute.Name.ToString() is "SuppressMessage" or "SuppressMessageAttribute"
                && attribute.ArgumentList?.Arguments.Count >= 2
                && StringValue(attribute.ArgumentList.Arguments[1].Expression)?.StartsWith("RS0030", StringComparison.Ordinal) == true)
            .Select(attribute => new Rs0030Suppression(
                file,
                attribute.Parent!.Parent!,
                attribute.ArgumentList!.Arguments
                    .Where(argument => argument.NameEquals?.Name.Identifier.ValueText == "Justification")
                    .Select(argument => StringValue(argument.Expression))
                    .FirstOrDefault()));

    private static string? StringValue(ExpressionSyntax expression)
        => expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression)
            ? literal.Token.ValueText
            : null;

    private sealed record Rs0030Suppression(string File, SyntaxNode Member, string? Justification);

    [GeneratedRegex(@"#pragma\s+warning\s+disable\b[^\n]*\bRS0030\b")]
    private static partial Regex Rs0030Pragma();

    [GeneratedRegex(@"#pragma\s+warning\s+disable\b[^\n]*\bFSTMSG001\b")]
    private static partial Regex Fstmsg001Pragma();

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Recall.slnx")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new InvalidOperationException("Could not find Recall.slnx above the test output directory.");
    }
}

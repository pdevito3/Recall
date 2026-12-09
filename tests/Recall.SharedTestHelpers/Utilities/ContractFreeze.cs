namespace Recall.SharedTestHelpers.Utilities;

using TUnit.Core;
using TUnit.Core.Interfaces;

public static class ContractFreeze
{
    public const string Category = "ContractFreeze";

    public const string WriteVariable = "FREEZE_CONTRACTS_WRITE";

    public const string OffReason = "The contract freeze is off. To turn it on, set FreezeContracts to true in "
        + "Directory.Build.props, then run `dotnet run scripts/freeze-contracts.cs` to write the baselines. See "
        + "docs/backend.md#freeze-the-released-contracts.";

#if FREEZE_CONTRACTS
    public static bool IsOn => true;
#else
    public static bool IsOn => false;
#endif

    public static bool WritesBaselines => Environment.GetEnvironmentVariable(WriteVariable) == "1" && !InCi;

    public static bool WritesAdditions => !InCi;

    private static bool InCi => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI"));

    public static string PathOf(string file) => Path.Combine(RepositoryRoot(), file);

    public static IReadOnlyList<string> ReadBaseline(string file)
    {
        var path = PathOf(file);
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"The contract freeze is on, and the baseline {file} is missing. Run "
                + "`dotnet run scripts/freeze-contracts.cs` to write it, or set FreezeContracts to false in "
                + "Directory.Build.props.");
        }

        var lines = File.ReadAllLines(path)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .ToList();
        if (lines.Count == 0)
        {
            throw new InvalidOperationException($"The contract freeze is on, and the baseline {file} has no entry. Run "
                + "`dotnet run scripts/freeze-contracts.cs` to write it.");
        }

        return lines;
    }

    public static string AdditionFailure(string file, string name, string line) => WritesAdditions
        ? $"""{name}: the test wrote the line "{line}" into {file}. Commit the file with the change."""
        : $"""{name}: {file} has no line "{line}". Put the line in the file, in place of the line of {name} if it has """
            + "one, and commit the file with the change.";

    public static void WriteBaseline(string file, IEnumerable<string> header, IEnumerable<string> lines)
        => File.WriteAllLines(PathOf(file), [.. header.Select(line => $"# {line}"), .. lines]);

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory.GetFiles("*.slnx").Length == 0)
            directory = directory.Parent ?? throw new InvalidOperationException("The test found no .slnx file above its folder.");

        return directory.FullName;
    }
}

public sealed class FrozenContractAttribute() : CategoryAttribute(ContractFreeze.Category), ITestRegisteredEventReceiver
{
    public ValueTask OnTestRegistered(TestRegisteredContext context)
    {
        if (!ContractFreeze.IsOn)
            context.SetSkipped(ContractFreeze.OffReason);

        return ValueTask.CompletedTask;
    }
}

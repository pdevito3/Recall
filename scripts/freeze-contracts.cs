// Nothing publishes this script, so it needs no native AOT packages.
#:property PublishAot=false

using System.Diagnostics;
using System.Xml.Linq;

if (args.Length > 0)
{
    Console.Error.WriteLine("Usage: dotnet run scripts/freeze-contracts.cs");
    return 1;
}

if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI")))
{
    Console.Error.WriteLine("""
        The CI variable is set, so the script writes no baseline: in a CI pipeline, it would write the baselines from the
        code, and the freeze could not fail. If your shell sets CI by accident, run the script without it:
          env -u CI dotnet run scripts/freeze-contracts.cs
        In PowerShell, run Remove-Item Env:CI first.
        """);
    return 1;
}

// SAFETY: dotnet run sets EntryPointFileDirectoryPath for a file-based script.
var root = Path.GetFullPath(Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!, ".."));
var freeze = XDocument.Load(Path.Combine(root, "Directory.Build.props")).Descendants("FreezeContracts").FirstOrDefault()?.Value.Trim();
if (!string.Equals(freeze, "true", StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("The contract freeze is off. Set FreezeContracts to true in Directory.Build.props, then run this script again.");
    return 1;
}

// A test project with no freeze test runs no test, and exit code 8 says so.
string[] freezeTests =
[
    "test", "--solution", "Recall.slnx",
    "--treenode-filter", "/*/*/*/*[Category=ContractFreeze]",
    "--ignore-exit-code", "8",
];
if (await RunAsync(freezeTests, ("FREEZE_CONTRACTS_WRITE", "1")) is not 0)
{
    Console.Error.WriteLine("dotnet test failed, so the baselines may be incomplete. Correct the failure and run the script again.");
    return 1;
}

if (await RunAsync(["build", "Recall.Server/Recall.Server.csproj", "--configuration", "Debug"]) is not 0)
{
    Console.Error.WriteLine("The Debug build of the Server failed, so the v1 OpenAPI document is not current. Correct the "
        + "failure and run the script again.");
    return 1;
}

if (await RunAsync(["run", "scripts/openapi-breaks.cs", "--", "--write"]) is not 0)
{
    Console.Error.WriteLine("scripts/openapi-breaks.cs could not write the v1 OpenAPI baseline. Correct the failure and run the script again.");
    return 1;
}

Console.WriteLine("The baselines are written. Commit the files that git status shows.");
return 0;

async Task<int> RunAsync(string[] arguments, params (string Name, string Value)[] environment)
{
    var startInfo = new ProcessStartInfo("dotnet", arguments) { WorkingDirectory = root };
    foreach (var (name, value) in environment)
        startInfo.Environment[name] = value;
    using var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"The script could not start dotnet {arguments[0]}.");
    await process.WaitForExitAsync();
    return process.ExitCode;
}

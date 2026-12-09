#!/usr/bin/env dotnet
// The new-feature job of CI. It runs scripts/new-feature.cs for two sample entities, then lints, builds, and tests the
// result, on a throwaway copy of the checkout. See job.cs.
//
//   dotnet run scripts/ci/new-feature.cs

#:include job.cs

Dictionary<string, Step[]> examples = new()
{
    ["keep"] = [],
};

var choice = args switch
{
    [] => "keep",
    ["--examples", var value] => value,
    _ => "",
};
if (!examples.TryGetValue(choice, out var examplesSteps))
{
    Console.Error.WriteLine($"Usage: dotnet run scripts/ci/new-feature.cs -- [--examples {string.Join('|', examples.Keys)}]");
    return 1;
}

const string CarrierFields = "Name:text, Notes:text?, Code:text:public, MaxLoad:int, IsActive:bool, ReceivedOn:date, CountedAt:instant, ServiceDay:zoned-date";
const string ShipmentFields = "Label:text:public, Carrier:ref, Memo:text?, Count:int, Fragile:bool, SeenAt:instant";

void GenerateSamples(JobCopy copy)
{
    copy.Run("dotnet", "run", "scripts/new-feature.cs", "--", "Carrier", "--entrypoints", "http,mcp", "--fields", CarrierFields);
    copy.Run("dotnet", "run", "scripts/new-feature.cs", "--", "Shipment", "--entrypoints", "http,mcp", "--fields", ShipmentFields);
}

return Job.Run("new-feature",
[
    .. examplesSteps,
    new("Generate the sample features", GenerateSamples),
    new("Fail if a second run changes a file", copy =>
    {
        copy.CommitAll("Add the sample features");
        GenerateSamples(copy);
        copy.FailOnChanges("A second run of scripts/new-feature.cs with the same input changed the files above.");
    }),
    new("Fail if a run again after a delete keeps a migration that does not match", copy =>
    {
        var added = copy.Output("git", "show", "--name-only", "--diff-filter=A", "--format=", "HEAD")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Where(file => file.Contains("Carrier", StringComparison.Ordinal) && !file.Contains("/Migrations/", StringComparison.Ordinal))
            .ToList();
        if (added.Count == 0)
            throw new StepFailure("The last commit added no Carrier file to delete.");
        foreach (var file in added)
            copy.DeleteFile(file);

        var (exitCode, output, error) = copy.Capture("dotnet", "run", "scripts/new-feature.cs", "--", "Carrier", "--fields", "Name:text, Rating:int");
        Console.WriteLine(output + error);
        if (exitCode == 0)
            throw new StepFailure("The script ran again on a kept migration and exited 0.");
        if (!(output + error).Contains("AddCarriers", StringComparison.Ordinal))
            throw new StepFailure("The script stopped, but its message does not name the migration AddCarriers.");

        copy.Run("git", "reset", "--quiet", "--hard", "HEAD");
        copy.Run("git", "clean", "--force", "-d", "--quiet");
    }),
    new("Build the solution", copy => copy.Run("dotnet", "build", "Recall.slnx", "-p:OpenApiGenerateDocuments=false")),
    // The sample tools are new MCP contracts. When the contract freeze is on, a developer commits their lines in the
    // baseline, so the job writes them as a local run does. A removal still fails in the next step.
    new("Add the sample tools to the contract baselines", copy => copy.Status("env", "-u", "CI", "dotnet", "test",
        "--solution", "Recall.slnx", "--no-build", "-p:OpenApiGenerateDocuments=false",
        "--treenode-filter", "/*/*/*/*[Category=ContractFreeze]", "--ignore-exit-code", "8")),
    new("Run the .NET tests", copy => copy.Run("dotnet", "test", "--solution", "Recall.slnx", "--no-build", "-p:OpenApiGenerateDocuments=false")),
]);

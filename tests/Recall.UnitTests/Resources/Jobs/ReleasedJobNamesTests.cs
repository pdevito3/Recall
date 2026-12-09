namespace Recall.UnitTests.Resources.Jobs;

using System.Reflection;
using BackWave.Jobs;
using Recall.Server.Resources.Entrypoints;
using Recall.Server.Resources.Jobs;
using Recall.SharedTestHelpers.Utilities;
using Shouldly;

/// <summary>
/// BackWave stores the wire name with each job, so a deploy that drops a released name quarantines the stored jobs.
/// The baseline file lists the released names. A removal fails. A new job fails until its name is committed in the file:
/// a local run adds the name to the file, and a CI run prints it. The wire name test runs only when the contract freeze
/// is on.
/// </summary>
public class ReleasedJobNamesTests
{
    private const string JobNamesFile = "tests/Recall.UnitTests/Resources/Jobs/released-job-names.txt";

    private static readonly string[] Header =
    [
        "The wire name of each released job, one on each line. BackWave stores the name with each job, so a released",
        "name does not change. See ReleasedJobNamesTests.",
    ];

    [Test]
    [FrozenContract]
    public void no_released_job_wire_name_goes_away()
    {
        // Arrange
        var current = Jobs().Select(j => j.Job.WireName).ToHashSet(StringComparer.Ordinal);
        if (ContractFreeze.WritesBaselines)
            ContractFreeze.WriteBaseline(JobNamesFile, Header, current.Order(StringComparer.Ordinal));
        var released = ContractFreeze.ReadBaseline(JobNamesFile).ToHashSet(StringComparer.Ordinal);

        // Act
        var removed = released.Except(current)
            .Select(name => $"{name}: a released job has this wire name, and BackWave quarantines a stored job with an "
                + "unknown name. Restore the wire name. To change the payload in a way that the stored jobs cannot "
                + "decode, add a job with a new wire name, and keep the old job until no stored job has its name.");
        var gaps = removed.Order(StringComparer.Ordinal).ToList();
        var added = gaps.Count == 0 ? current.Except(released).Order(StringComparer.Ordinal).ToList() : [];
        if (ContractFreeze.WritesAdditions && added.Count > 0)
            File.WriteAllLines(ContractFreeze.PathOf(JobNamesFile), [.. File.ReadAllLines(ContractFreeze.PathOf(JobNamesFile)), .. added]);

        // Assert
        current.ShouldNotBeEmpty();
        gaps.ShouldBeEmpty();
        added.Select(name => ContractFreeze.AdditionFailure(JobNamesFile, name, name)).ShouldBeEmpty();
    }

    [Test]
    public void each_job_names_a_queue_that_a_worker_group_claims()
    {
        // Arrange
        var jobs = Jobs();
        var settings = new JobOptions();
        var claimed = new[]
            {
                JobHosting.SystemWorkers(settings),
                JobHosting.CleanupWorkers(settings),
                JobHosting.TranscriptionWorkers(settings),
                JobHosting.SummaryWorkers(settings),
            }
            .SelectMany(group => group.Policy.Queues)
            .ToHashSet(StringComparer.Ordinal);

        // Act
        var gaps = jobs
            .Where(j => !claimed.Contains(j.Job.Queue))
            .Select(j => $"{j.Name} ({j.Job.WireName}): its queue '{j.Job.Queue}' is not a queue of a worker group in "
                + "JobHosting, so no worker runs it. Set Queue on [Job], for example "
                + "[Job(\"wire-name\", Queue = JobHosting.SystemQueue)].")
            .ToList();

        // Assert
        jobs.ShouldNotBeEmpty();
        gaps.ShouldBeEmpty();
    }

    // Reflection, a test: it reads the [Job] of each job method and job type of the Server
    private static List<(string Name, JobAttribute Job)> Jobs()
        => typeof(EntrypointRegistration).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static
                    | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Select(method => (Name: $"{type.FullName}.{method.Name}", Job: method.GetCustomAttribute<JobAttribute>()))
                .Prepend((Name: type.FullName!, Job: type.GetCustomAttribute<JobAttribute>())))
            .Where(j => j.Job is not null)
            .Select(j => (j.Name, j.Job!))
            .ToList();
}

namespace Recall.UnitTests.Resources.Jobs;

using System.Reflection;
using BackWave.Jobs;
using Recall.Server.Resources.Entrypoints;
using Recall.Server.Resources.Jobs;
using Shouldly;

/// <summary>
/// BackWave stores the wire name with each job, so a deploy that drops a released name quarantines the stored jobs.
/// The snapshot file lists the released names. A removal fails. The test adds the name of a new job to the file, so
/// commit the file with the job.
/// </summary>
public class ReleasedJobNamesTests
{
    private const string JobNamesFile = "tests/Recall.UnitTests/Resources/Jobs/released-job-names.txt";

    [Test]
    public void no_released_job_wire_name_goes_away()
    {
        // Arrange
        var released = SnapshotLines(JobNamesFile).ToHashSet(StringComparer.Ordinal);
        var current = Jobs().Select(j => j.Job.WireName).ToHashSet(StringComparer.Ordinal);

        // Act
        var removed = released.Except(current)
            .Select(name => $"{name}: a released job has this wire name, and BackWave quarantines a stored job with an "
                + "unknown name. Restore the wire name. To change the payload in a way that the stored jobs cannot "
                + "decode, add a job with a new wire name, and keep the old job until no stored job has its name.");
        var gaps = removed.Order(StringComparer.Ordinal).ToList();
        if (gaps.Count == 0)
            AppendLines(JobNamesFile, current.Except(released).Order(StringComparer.Ordinal));

        // Assert
        current.ShouldNotBeEmpty();
        gaps.ShouldBeEmpty();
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

    private static void AppendLines(string file, IEnumerable<string> lines)
    {
        var added = lines.ToList();
        if (added.Count > 0)
            File.AppendAllLines(Path.Combine(RepositoryRoot(), file), added);
    }

    private static IEnumerable<string> SnapshotLines(string file)
        => File.ReadAllLines(Path.Combine(RepositoryRoot(), file))
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'));

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory.GetFiles("*.slnx").Length == 0)
            directory = directory.Parent ?? throw new InvalidOperationException("The test found no .slnx file above its folder.");

        return directory.FullName;
    }
}

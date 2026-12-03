namespace Recall.FunctionalTests.FunctionalTests.Jobs;

using System.Diagnostics;
using BackWave.Jobs;
using Recall.Server.Resources;
using Recall.Server.Resources.Jobs;
using Serilog.Events;
using Shouldly;
using TestUtilities;

/// <summary>A job that throws what no step expected is a fault of the server: one Error line and one count of app.errors, with no text of a person.</summary>
public class JobFailureTelemetryTests : TestBase
{
    private const string Marker = "text of a person";
    private const string WireName = "a-failing-job";

    private static Task RunAsync(Func<Task> execute, JobContext context)
    {
        var filtered = JobFailureFilter.Applied(new JobModule
        {
            Registrations =
            [
                new JobRegistration
                {
                    WireName = WireName,
                    JobType = typeof(string),
                    Queue = "a-queue",
                    Deserialize = _ => null!,
                    Serialize = _ => [],
                    Execute = (_, _, _, _) => execute(),
                },
            ],
            Handlers = [],
            ContainingTypes = [],
        });
        return filtered.Registrations[0].Execute(null!, null!, context, CancellationToken.None);
    }

    [Test]
    public async Task an_unexpected_exception_gives_one_error_line_with_the_job_and_one_count_and_no_message()
    {
        // Arrange
        var context = new JobContext { JobId = Guid.NewGuid(), Attempt = 2 };
        using var trace = new OneTrace();

        // Act
        await Should.ThrowAsync<JobFailureException>(() => RunAsync(() => throw new InvalidOperationException(Marker), context));

        // Assert
        var line = trace.LogsAt(LogEventLevel.Error).ShouldHaveSingleItem();
        line.Properties["JobId"].ToString().ShouldBe(context.JobId.ToString());
        line.Properties["JobName"].ToString().ShouldBe($"\"{WireName}\"");
        line.Properties["Attempt"].ToString().ShouldBe("2");
        line.Exception.ShouldBeOfType<JobFailureException>().Message.ShouldBe(typeof(InvalidOperationException).FullName);
        line.Exception!.ToString().ShouldNotContain(Marker);
        trace.PointsOf("app.errors").ShouldHaveSingleItem().Tags["exception.type"].ShouldBe(nameof(InvalidOperationException));
    }

    [Test]
    public async Task an_exception_that_a_span_in_the_job_counted_counts_once()
    {
        // Arrange
        var context = new JobContext { JobId = Guid.NewGuid(), Attempt = 1 };
        using var trace = new OneTrace();

        // Act
        await Should.ThrowAsync<JobFailureException>(() => RunAsync(
            () =>
            {
                var thrown = new InvalidOperationException(Marker);
                Telemetry.RecordError(Activity.Current, thrown);
                throw thrown;
            },
            context));

        // Assert
        trace.PointsOf("app.errors").Count.ShouldBe(1);
        trace.LogsAt(LogEventLevel.Error).Count.ShouldBe(1);
    }

    [Test]
    public async Task an_exception_that_a_span_in_the_job_only_marked_failed_counts_once()
    {
        // Arrange
        var context = new JobContext { JobId = Guid.NewGuid(), Attempt = 1 };
        using var trace = new OneTrace();

        // Act
        await Should.ThrowAsync<JobFailureException>(() => RunAsync(
            () =>
            {
                var thrown = new InvalidOperationException(Marker);
                Telemetry.MarkFailed(Activity.Current, thrown);
                throw thrown;
            },
            context));

        // Assert
        trace.PointsOf("app.errors").ShouldHaveSingleItem().Tags["exception.type"].ShouldBe(nameof(InvalidOperationException));
        trace.LogsAt(LogEventLevel.Error).Count.ShouldBe(1);
    }

    [Test]
    public async Task a_planned_try_again_gives_no_error_line_and_no_count()
    {
        // Arrange
        var context = new JobContext { JobId = Guid.NewGuid(), Attempt = 1 };
        using var trace = new OneTrace();

        // Act
        await Should.ThrowAsync<JobSafeTextException>(() => RunAsync(() => throw new JobSafeTextException("The job tries again."), context));

        // Assert
        trace.LogsAt(LogEventLevel.Error).ShouldBeEmpty();
        trace.PointsOf("app.errors").ShouldBeEmpty();
    }
}

// Each type in this file is a fixture for JobLogTests. A type named "Clean..." breaks no rule. Each other type logs the
// exception of a job in one way. Do not fix the violations.

namespace Recall.ArchitectureFixtures.Domain.Things.Jobs;

using Serilog;

public static class LogsTheException
{
    public static void Log(ILogger logger, Exception exception) => logger.Warning(exception, "The thing failed");
}

public static class LogsTheMessage
{
    public static void Log(ILogger logger, Exception exception) => logger.Error("The thing failed with {Message}", exception.Message);
}

public static class LogsTheExceptionAsAProperty
{
    public static void Log(ILogger logger, InvalidOperationException exception) => logger.Warning("The thing failed with {Fault}", exception);
}

public static class InterpolatesTheException
{
    public static string Text(InvalidOperationException exception) => $"The thing failed with {exception}";
}

public static class LogsTheTextOfTheException
{
    public static void Log(ILogger logger, Exception exception) => logger.Warning("The thing failed with {Text}", exception.ToString());
}

public static class AddsTheExceptionToAText
{
    public static void Log(ILogger logger, Exception exception) => logger.Warning("The thing failed with " + exception);
}

public static class LogsThroughTheStaticLog
{
    public static void Log(Exception exception) => Serilog.Log.Warning(exception, "The thing failed");
}

public static class WritesTheExceptionAtALevel
{
    public static void Log(ILogger logger, Exception exception)
        => logger.Write(Serilog.Events.LogEventLevel.Warning, exception, "The thing failed");
}

public static class CleanLogsAJobFailure
{
    public static void Log(ILogger logger, Exception exception)
        => logger.Error(new Recall.Server.Resources.Jobs.JobFailureException(exception), "The thing failed with {FaultType}", exception.GetType().Name);
}

public static class CleanLogsTheType
{
    public static void Log(ILogger logger, Exception exception)
        => logger.Warning("The thing failed with {FaultType}", exception.GetType().Name);
}

public sealed class CleanHostedServiceLogsTheException : Microsoft.Extensions.Hosting.BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Serilog.Log.Logger.Error(new InvalidOperationException(), "The watch failed");
        return Task.CompletedTask;
    }
}

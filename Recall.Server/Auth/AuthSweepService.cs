namespace Recall.Server.Auth;

using OpenTelemetry;
using Resources;
using Serilog;

public sealed class AuthSweepService(IServiceScopeFactory scopeFactory, TimeProvider timeProvider) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);
    private static readonly ILogger Logger = Log.ForContext<AuthSweepService>();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await SweepAsync(stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // The next run tries again. An exception here would stop the host.
                    Logger.Here().Error(exception, "The sweep of the sign-in tables failed");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>A sweep with no row to delete writes no span. A sweep that deletes or fails starts the root trace.</summary>
    public async Task SweepAsync(CancellationToken cancellationToken)
    {
        ActivityScope? trace = null;
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<SessionStore>();
            using (SuppressInstrumentationScope.Begin())
            {
                if (!await store.HasRowsToSweepAsync(cancellationToken))
                    return;
            }

            trace = Telemetry.TraceRoot([], "auth.sweep");
            await store.SweepAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            trace ??= Telemetry.TraceRoot([], "auth.sweep");
            Telemetry.RecordError(trace.Activity, exception);
            throw;
        }
        finally
        {
            trace?.Dispose();
        }
    }
}

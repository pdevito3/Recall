namespace Recall.FunctionalTests.TestUtilities;

using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore.Diagnostics;

/// <summary>
/// Makes each SQL command of a trace that a test armed run for <see cref="Delay"/> more. All tests share one app, so
/// the trace ID keeps the delay inside the test that armed it.
/// </summary>
public sealed class SlowCommands : DbCommandInterceptor
{
    public static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(250);

    private readonly ConcurrentDictionary<ActivityTraceId, byte> _armed = new();

    public void Arm(ActivityTraceId traceId) => _armed.TryAdd(traceId, 0);

    public void Disarm(ActivityTraceId traceId) => _armed.TryRemove(traceId, out _);

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        await WaitWhenArmedAsync(cancellationToken);
        return result;
    }

    public override async ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        await WaitWhenArmedAsync(cancellationToken);
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await WaitWhenArmedAsync(cancellationToken);
        return result;
    }

    private Task WaitWhenArmedAsync(CancellationToken cancellationToken)
        => Activity.Current is { } current && _armed.ContainsKey(current.TraceId)
            ? Task.Delay(Delay, cancellationToken)
            : Task.CompletedTask;
}

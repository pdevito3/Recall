namespace Recall.IntegrationTests.Domain.Recordings;

using System.Collections.Concurrent;
using BackWave.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using Recall.Server.Databases;
using Recall.Server.Domain.Recordings;
using Recall.Server.Domain.Recordings.Jobs;
using Recall.Server.Domain.Tenants;
using Recall.Server.Resources.Storage;
using Recall.SharedTestHelpers.EntityGraphs;
using Recall.SharedTestHelpers.Utilities;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Shouldly;

/// <summary>A sweep that finds no work writes no line, so an idle server stays quiet.</summary>
[NotInParallel("static-logger")]
public sealed class RecordingSweepLogTests : IAsyncDisposable
{
    private readonly SqliteTestDatabase _database = new();
    private readonly string _fileRoot = Directory.CreateTempSubdirectory("recall_sweep_log_").FullName;

    public async ValueTask DisposeAsync()
    {
        await _database.DisposeAsync();
        Directory.Delete(_fileRoot, recursive: true);
    }

    private sealed class Lines : ILogEventSink
    {
        private readonly ConcurrentQueue<LogEvent> _all = new();

        // Another test can build a logger while Log.Logger is swapped, so only the lines of the sweep count.
        public List<LogEvent> OfTheSweep => _all.Where(line => line.Properties.TryGetValue("SourceContext", out var source)
            && source.ToString() == $"\"{typeof(RecordingSweep).FullName}\"").ToList();

        public void Emit(LogEvent logEvent) => _all.Enqueue(logEvent);
    }

    // The sweep takes its logger from Log.Logger when it is built, so only that moment needs the swap.
    private static RecordingSweep SweepWithLinesIn(Lines lines, IServiceProvider services, FileStore fileStore)
    {
        var main = Log.Logger;
        Log.Logger = new LoggerConfiguration().WriteTo.Sink(lines).CreateLogger();
        try
        {
            return new RecordingSweep(services.GetRequiredService<IServiceScopeFactory>(), fileStore, Substitute.For<IJobStore>(), TimeProvider.System);
        }
        finally
        {
            Log.Logger = main;
        }
    }

    [Test]
    public async Task an_idle_sweep_writes_no_line_and_a_sweep_that_removes_a_folder_writes_one()
    {
        // Arrange
        await using var services = TestFixture.BuildServiceProvider(_ => { }, _database.ConnectionString);
        var seed = TestSeed.Generate();
        await using (var scope = services.GetRequiredService<IServiceScopeFactory>().CreateSystemScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await dbContext.Database.MigrateAsync();
            dbContext.Tenants.Add(seed.Tenant);
            dbContext.Users.Add(seed.User);
            await dbContext.SaveChangesAsync();
        }

        var fileStore = new FileStore(Options.Create(new FileStoreOptions { Root = _fileRoot }));
        var lines = new Lines();
        var sweep = SweepWithLinesIn(lines, services, fileStore);

        // Act
        await sweep.RunAsync(CancellationToken.None);
        var linesOfIdleSweep = lines.OfTheSweep;
        using (var content = new MemoryStream([1]))
            await fileStore.WriteAsync(FileKey.ForTenant(seed.Tenant.Id, RecordingFiles.RootFolder, "usr_that_is_gone", "rec_1", "audio.webm"), content, CancellationToken.None);
        await sweep.RunAsync(CancellationToken.None);

        // Assert
        linesOfIdleSweep.ShouldBeEmpty();
        lines.OfTheSweep.ShouldHaveSingleItem().Properties["RemovedCount"].ToString().ShouldBe("1");
    }
}

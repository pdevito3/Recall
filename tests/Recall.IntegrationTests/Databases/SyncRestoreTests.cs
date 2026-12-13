namespace Recall.IntegrationTests.Databases;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Recall.Server.Auth.Entities;
using Recall.Server.Databases;
using Recall.Server.Databases.Sqlite;
using Recall.Server.Domain.Sync.Dtos;
using Recall.Server.Domain.Sync.Features;
using Recall.Server.Domain.Sessions.Dtos;
using Recall.Server.Domain.Users;
using Recall.Server.Domain.UserSettings.Dtos;
using Recall.Server.Domain.UserSettings.Features;
using Recall.Server.Exceptions;
using Recall.SharedTestHelpers.EntityGraphs;
using Recall.SharedTestHelpers.Utilities;
using Shouldly;

/// <summary>A restore is a copy of the data file while the server is stopped, so each test owns its file and starts the server again.</summary>
public sealed class SyncRestoreTests : IAsyncDisposable
{
    private readonly SqliteTestDatabase _database = new();
    private readonly SqliteTestDatabase _backup = new();
    private ServiceProvider? _server;

    public async ValueTask DisposeAsync()
    {
        if (_server is not null)
            await _server.DisposeAsync();
        await _database.DisposeAsync();
        await _backup.DisposeAsync();
    }

    [Test]
    [Property("Rule", "SES-17")]
    public async Task a_cursor_from_before_a_restore_gets_422_also_after_new_saves_bring_the_feed_to_it()
    {
        // Arrange
        var server = await StartAsync();
        var owner = await AddOwnerAsync(server);
        var backedUp = await ChangeAsync(server, owner, version: 0, capture: false);
        await StopAsync();
        Copy(from: _database, to: _backup);

        server = await StartAsync();
        var phoneOn = await ChangeAsync(server, owner, backedUp.Version, capture: true);
        var phone = await PullAsync(server, owner, cursor: null);
        await ChangeAsync(server, owner, phoneOn.Version, capture: false);
        await StopAsync();
        Copy(from: _backup, to: _database);

        server = await StartAsync();
        var tabletZone = await ChangeAsync(server, owner, backedUp.Version, capture: false, zone: "Europe/Tallinn");

        // Act
        var refusal = await Should.ThrowAsync<ValidationException>(() => PullAsync(server, owner, phone.Cursor));
        var fresh = await PullAsync(server, owner, cursor: null);

        // Assert
        phone.Settings!.LocationCaptureEnabled.ShouldBeTrue();
        tabletZone.Version.ShouldBe(phone.Settings.Version);
        refusal.Property.ShouldBe("cursor");
        fresh.Settings!.LocationCaptureEnabled.ShouldBeFalse();
        fresh.Settings.TimeZone.ShouldBe("Europe/Tallinn");
    }

    [Test]
    [Property("Rule", "SES-17")]
    public async Task a_settings_save_from_a_copy_of_before_a_restore_is_stale_with_no_pull_and_changes_nothing()
    {
        // Arrange
        var server = await StartAsync();
        var owner = await AddOwnerAsync(server);
        var backedUp = await ChangeAsync(server, owner, version: 0, capture: false);
        await StopAsync();
        Copy(from: _database, to: _backup);

        server = await StartAsync();
        var phone = await ChangeAsync(server, owner, backedUp.Version, capture: true, syncEpoch: backedUp.SyncEpoch);
        await ChangeAsync(server, owner, phone.Version, capture: false, syncEpoch: phone.SyncEpoch);
        await StopAsync();
        Copy(from: _backup, to: _database);

        server = await StartAsync();
        var tabletZone = await ChangeAsync(server, owner, backedUp.Version, capture: false, zone: "Europe/Tallinn");

        // Act
        await Should.ThrowAsync<StaleSyncEpochException>(
            () => ChangeAsync(server, owner, phone.Version, capture: true, approval: false, syncEpoch: phone.SyncEpoch));
        var stored = await DeviceOf(server, owner).SendAsync(new GetUserSetting.Query());

        // Assert
        tabletZone.Version.ShouldBe(phone.Version);
        (stored.LocationCaptureEnabled, stored.RequirePeopleProposalApproval, stored.TimeZone, stored.Version)
            .ShouldBe((false, true, "Europe/Tallinn", tabletZone.Version));
        stored.SyncEpoch.ShouldNotBe(phone.SyncEpoch);
    }

    [Test]
    [Property("Rule", "SES-17")]
    public async Task a_start_with_no_restore_keeps_the_cursor()
    {
        // Arrange
        var server = await StartAsync();
        var owner = await AddOwnerAsync(server);
        var first = await ChangeAsync(server, owner, version: 0, capture: false);
        var pulled = await PullAsync(server, owner, cursor: null);
        await StopAsync();
        server = await StartAsync();
        await ChangeAsync(server, owner, first.Version, capture: true);

        // Act
        var next = await PullAsync(server, owner, pulled.Cursor);
        var saved = await ChangeAsync(server, owner, next.Settings!.Version, capture: false, syncEpoch: first.SyncEpoch);

        // Assert
        next.Settings.LocationCaptureEnabled.ShouldBeTrue();
        saved.LocationCaptureEnabled.ShouldBeFalse();
    }

    /// <summary>Runs the start of the server, as <c>Program</c> does before Kestrel binds.</summary>
    private async Task<ServiceProvider> StartAsync()
    {
        _server = TestFixture.BuildServiceProvider(_ => { }, _database.ConnectionString);
        await new MigrationHostedService<AppDbContext>(_server.GetRequiredService<IServiceScopeFactory>(),
            _server.GetRequiredService<IConfiguration>(), _server.GetRequiredService<WalScrub>()).StartAsync(CancellationToken.None);
        return _server;
    }

    private async Task StopAsync()
    {
        await _server!.DisposeAsync();
        _server = null;
        SqliteConnection.ClearAllPools();
    }

    private static void Copy(SqliteTestDatabase from, SqliteTestDatabase to)
    {
        using var source = new SqliteConnection(from.ConnectionString);
        using var target = new SqliteConnection(to.ConnectionString);
        source.Open();
        target.Open();
        source.BackupDatabase(target);
    }

    private static async Task<User> AddOwnerAsync(ServiceProvider server)
    {
        await new TestingServiceScope(server).StartGraph(out _)
            .AddTenant(out var tenant)
            .AddUser(out var owner)
            .Under(tenant)
            .BuildAsync();
        return owner;
    }

    private static TestingServiceScope DeviceOf(ServiceProvider server, User owner)
    {
        var scope = new TestingServiceScope(server);
        scope.SetAppSession(owner.Identifier, SessionKind.Native);
        return scope;
    }

    private static Task<UserSettingDto> ChangeAsync(ServiceProvider server, User owner, uint version, bool capture, string? zone = null,
        bool approval = true, string? syncEpoch = null)
        => DeviceOf(server, owner).SendAsync(new ChangeUserSetting.Command(new UserSettingChangeDto
        {
            TimeZoneMode = zone is null ? "FollowDevice" : "Fixed",
            TimeZone = zone,
            LocationCaptureEnabled = capture,
            RequirePeopleProposalApproval = approval,
            Version = version,
            SyncEpoch = syncEpoch,
        }));

    private static Task<SyncChangePageDto> PullAsync(ServiceProvider server, User owner, string? cursor)
        => DeviceOf(server, owner).SendAsync(new GetSyncChangePage.Query(CursorPageParametersDto.From(cursor, null, 50, 200)));
}

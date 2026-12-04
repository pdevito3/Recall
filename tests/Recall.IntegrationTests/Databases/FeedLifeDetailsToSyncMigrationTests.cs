namespace Recall.IntegrationTests.Databases;

using MediatR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Recall.Server.Databases;
using Recall.Server.Domain.LifeDetails;
using Recall.Server.Domain.Sessions;
using Recall.Server.Domain.Sessions.Dtos;
using Recall.Server.Domain.Sync.Dtos;
using Recall.Server.Domain.Sync.Features;
using Recall.Server.Domain.Tenants;
using Recall.Server.Domain.TimeZones;
using Recall.SharedTestHelpers.EntityGraphs;
using Recall.SharedTestHelpers.Utilities;
using Shouldly;

public sealed class FeedLifeDetailsToSyncMigrationTests : IAsyncDisposable
{
    private const string MigrationBefore = "20261203223420_AddLifeDetails";
    private static readonly DateTimeOffset Noon = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly SqliteTestDatabase _database = new();
    private readonly ServiceProvider _services;

    public FeedLifeDetailsToSyncMigrationTests()
        => _services = TestFixture.BuildServiceProvider(_ => { }, _database.ConnectionString);

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        await _database.DisposeAsync();
    }

    [Test]
    [Property("Rule", "LD-20")]
    public async Task up_gives_each_life_detail_and_proposal_from_before_the_feed_a_feed_row_that_only_its_owner_pulls()
    {
        // Arrange
        await MigrateAsync(MigrationBefore);
        var owner = await AddOwnerAsync();
        var other = await AddOwnerAsync();
        var (detail, proposal, session) = await AddLifeDetailAndProposalAsync(owner, "I work at Mercy.", "I work at Acme.");
        var (otherDetail, otherProposal, _) = await AddLifeDetailAndProposalAsync(other, "I live in Ohio.", "I live in Texas.");

        // Act
        await MigrateAsync(target: null);
        var page = await PullAsync(owner, cursor: null);
        var otherPage = await PullAsync(other, cursor: null);

        // Assert
        page.LifeDetails.ShouldHaveSingleItem().Text.ShouldBe("I work at Mercy.");
        var sent = page.LifeDetailProposals.ShouldHaveSingleItem();
        (sent.Id, sent.TargetId, sent.Text, sent.SourceSessionId).ShouldBe((proposal.Id, detail.Id, "I work at Acme.", session.Id));
        page.Tombstones.ShouldBeEmpty();
        otherPage.LifeDetails.ShouldHaveSingleItem().Id.ShouldBe(otherDetail.Id);
        otherPage.LifeDetailProposals.ShouldHaveSingleItem().Id.ShouldBe(otherProposal.Id);
    }

    [Test]
    [Property("Rule", "LD-20")]
    public async Task down_deletes_the_feed_rows_of_life_details_and_proposals_and_gives_back_the_owner_guards()
    {
        // Arrange
        await MigrateAsync(target: null);
        var owner = await AddOwnerAsync();
        await AddLifeDetailAndProposalAsync(owner, "I work at Mercy.", "I work at Acme.");

        // Act
        await MigrateAsync(MigrationBefore);

        // Assert
        (await ScalarAsync("SELECT count(*) FROM sync_changes WHERE entity_type IN ('LifeDetail', 'LifeDetailProposal')")).ShouldBe(0L);
        (await ScalarAsync("SELECT count(*) FROM sync_changes WHERE entity_type = 'Session'")).ShouldBe(1L);
        (await ScalarAsync("""
            SELECT count(*) FROM sqlite_master WHERE type = 'trigger'
            AND name IN ('life_details_refuse_deleted_owner', 'life_detail_proposals_refuse_deleted_owner')
            """)).ShouldBe(2L);
    }

    private async Task<(LifeDetail Detail, LifeDetailProposal Proposal, Session Session)> AddLifeDetailAndProposalAsync(
        JournalOwner owner, string text, string proposed)
    {
        var session = Session.Create(owner.TenantId, owner.UserId, "device-1", Noon, null, TimeZoneId.Utc, Noon);
        var detail = LifeDetail.Create(owner.TenantId, owner.UserId, LifeDetailText.Of(text, "text"), heldCount: 0);
        var proposal = LifeDetailProposal.Create(owner.TenantId, owner.UserId,
            new ProposedChange.Change(detail.Id, LifeDetailText.Of(proposed, "text")), session.Id);
        await SaveAsync(owner, session, detail, proposal);
        return (detail, proposal, session);
    }

    private async Task<object?> ScalarAsync(string sql)
    {
        await using var connection = new SqliteConnection(_database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqliteCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }

    private async Task MigrateAsync(string? target)
    {
        await using var system = _services.GetRequiredService<IServiceScopeFactory>().CreateSystemScope();
        await system.ServiceProvider.GetRequiredService<AppDbContext>().GetService<IMigrator>().MigrateAsync(target);
    }

    private async Task<JournalOwner> AddOwnerAsync()
    {
        TestGraph.Start(out _)
            .AddTenant(out var tenant)
            .AddUser(out var user)
            .Under(tenant);
        await using var system = _services.GetRequiredService<IServiceScopeFactory>().CreateSystemScope();
        var dbContext = system.ServiceProvider.GetRequiredService<AppDbContext>();
        dbContext.Tenants.Add(tenant);
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();
        return new JournalOwner(user.Id, user.TenantId);
    }

    private async Task SaveAsync(JournalOwner owner, params object[] rows)
    {
        await using var journal = _services.GetRequiredService<IServiceScopeFactory>().CreateJournalScope(owner);
        var dbContext = journal.ServiceProvider.GetRequiredService<AppDbContext>();
        dbContext.AddRange(rows);
        await dbContext.SaveChangesAsync();
    }

    private async Task<SyncChangePageDto> PullAsync(JournalOwner owner, string? cursor)
    {
        await using var journal = _services.GetRequiredService<IServiceScopeFactory>().CreateJournalScope(owner);
        return await journal.ServiceProvider.GetRequiredService<IMediator>()
            .Send(new GetSyncChangePage.Query(CursorPageParametersDto.From(cursor, null, 50, 200)));
    }
}

namespace Recall.Server.Domain.Sync.Features;

using System.Diagnostics;
using Corrections.Mappings;
using Databases;
using Dtos;
using Exceptions;
using LifeDetails;
using LifeDetails.Mappings;
using MediatR;
using Microsoft.EntityFrameworkCore;
using People;
using People.Mappings;
using Sessions;
using Sessions.Dtos;
using Sessions.Mappings;
using UserSettings.Mappings;

public static class GetSyncChangePage
{
    public sealed record Query(CursorPageParametersDto Parameters) : IRequest<SyncChangePageDto>;

    public sealed class Handler(AppDbContext dbContext) : IRequestHandler<Query, SyncChangePageDto>
    {
        private const string AheadMessage = "The cursor is ahead of the server. Drop the synced rows and pull from the start.";
        private const string RestoredMessage = "Recall was restored from a backup after this cursor was given. Drop the synced rows and pull from the start.";

        public async Task<SyncChangePageDto> Handle(Query request, CancellationToken cancellationToken)
        {
            dbContext.RequireJournalOwner();
            var cursor = SyncCursor.Parse(request.Parameters.Cursor);
            var after = cursor.Sequence;
            // New saves after a restore can bring the feed to the sequence of the cursor again, so only the epoch shows it.
            if (await dbContext.IsSyncEpochGoneAsync(cursor.Epoch, cancellationToken))
                throw new ValidationException("cursor", RestoredMessage);
            var epoch = await dbContext.CurrentSyncEpochAsync(cancellationToken);

            var (page, hasMore) = await dbContext.SyncChanges
                .TagWithOperationCallSite("sync.page")
                .AsNoTracking()
                .Where(c => c.Sequence > after)
                .OrderBy(c => c.Sequence)
                .ToKeysetPageAsync(request.Parameters.PageSize, cancellationToken);

            if (page.Count == 0)
            {
                await ThrowWhenCursorPredatesARestoreAsync(after, cancellationToken);
                return new SyncChangePageDto { Cursor = new SyncCursor(after, epoch).Text };
            }

            var last = page[^1].Sequence;
            var live = page.Where(c => !c.IsTombstone).Select(c => c.EntityType).ToHashSet();
            var people = live.Contains(SyncEntityType.Person)
                ? await RowsAsync(dbContext.People, SyncEntityType.Person, "sync.people", after, last, cancellationToken)
                : [];
            var sessions = live.Contains(SyncEntityType.Session)
                ? await RowsAsync(dbContext.Sessions, SyncEntityType.Session, "sync.sessions", after, last, cancellationToken)
                : [];
            sessions.AddRange(await SessionsToSendAgainAsync(people, after, cancellationToken));
            var proposalPeople = await ProposalPeople.LoadAsync(dbContext, sessions, cancellationToken);
            return new SyncChangePageDto
            {
                Cursor = new SyncCursor(last, epoch).Text,
                HasMore = hasMore,
                Sessions = sessions.Select(s => s.ToSyncSessionDto(proposalPeople)).ToList(),
                People = people.Select(p => p.ToPersonDto()).ToList(),
                Corrections = live.Contains(SyncEntityType.Correction)
                    ? (await RowsAsync(dbContext.Corrections, SyncEntityType.Correction, "sync.corrections", after, last, cancellationToken))
                        .Select(c => c.ToCorrectionDto()).ToList()
                    : [],
                Settings = live.Contains(SyncEntityType.UserSettings)
                    ? (await RowsAsync(dbContext.UserSettings, SyncEntityType.UserSettings, "sync.settings", after, last, cancellationToken))
                        .Select(s => s.ToUserSettingDto(epoch)).FirstOrDefault()
                    : null,
                LifeDetails = live.Contains(SyncEntityType.LifeDetail)
                    ? (await RowsAsync(dbContext.LifeDetails, SyncEntityType.LifeDetail, "sync.life_details", after, last, cancellationToken))
                        .Select(d => d.ToLifeDetailDto()).ToList()
                    : [],
                LifeDetailProposals = live.Contains(SyncEntityType.LifeDetailProposal)
                    ? await LifeDetailReads.ProposalDtosAsync(dbContext,
                        await RowsAsync(dbContext.LifeDetailProposals, SyncEntityType.LifeDetailProposal, "sync.life_detail_proposals", after, last,
                            cancellationToken),
                        cancellationToken)
                    : [],
                Tombstones = page.Where(c => c.IsTombstone)
                    .Select(c => new SyncTombstoneDto { EntityType = c.EntityType.ToString(), Id = c.EntityId, ClientSessionId = c.ClientSessionId })
                    .ToList(),
            };
        }

        /// <summary>
        /// The Sessions that the device already holds, by a sync row at or before <paramref name="after"/>, and that a Person of the
        /// page joins as a match. A Session with a later row comes on its own page, mapped with the People of then.
        /// </summary>
        private async Task<List<Session>> SessionsToSendAgainAsync(List<Person> people, long after, CancellationToken cancellationToken)
        {
            if (people.Count == 0)
                return [];

            // EF translates the compare to an empty list from a local, not from a static field.
            IReadOnlyList<PersonProposal> none = [];
            var held = await dbContext.SyncChanges
                .TagWithOperationCallSite("sync.held_proposals")
                .AsNoTracking()
                .Where(c => c.EntityType == SyncEntityType.Session && c.Sequence <= after)
                .Join(dbContext.Sessions, c => c.EntityId, s => s.Id, (_, s) => s)
                .Where(s => s.PeopleProposals != none)
                .Select(s => new { s.Id, s.PeopleProposals })
                .ToListAsync(cancellationToken);
            var ids = SessionsToSendAgain.Of(held.Select(s => (s.Id, s.PeopleProposals)), people);
            Activity.Current?.SetTag("app.sync.sessions_sent_again", ids.Count);
            if (ids.Count == 0)
                return [];

            return await dbContext.Sessions
                .TagWithOperationCallSite("sync.sessions_sent_again")
                .AsNoTracking()
                .Where(s => ids.Contains(s.Id))
                .ToListAsync(cancellationToken);
        }

        private Task<List<TEntity>> RowsAsync<TEntity>(DbSet<TEntity> table, SyncEntityType type, string operation, long after, long last,
            CancellationToken cancellationToken)
            where TEntity : BaseEntity
            => dbContext.SyncChanges
                .TagWithOperationCallSite(operation)
                .AsNoTracking()
                .Where(c => c.EntityType == type && c.Sequence > after && c.Sequence <= last)
                .Join(table, c => c.EntityId, row => row.Id, (_, row) => row)
                .ToListAsync(cancellationToken);

        private async Task ThrowWhenCursorPredatesARestoreAsync(long after, CancellationToken cancellationToken)
        {
            if (after == SyncCursor.Start.Sequence)
                return;

            var newest = await dbContext.SyncChanges
                .TagWithOperationCallSite("sync.newest")
                .MaxAsync(c => (long?)c.Sequence, cancellationToken);
            if (after > (newest ?? SyncCursor.Start.Sequence))
                throw new ValidationException("cursor", AheadMessage);
        }
    }
}

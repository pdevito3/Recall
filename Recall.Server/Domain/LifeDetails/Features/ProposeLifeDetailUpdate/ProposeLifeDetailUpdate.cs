namespace Recall.Server.Domain.LifeDetails.Features;

using System.Diagnostics;
using Databases;
using Dtos;
using Exceptions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ModelProviders;
using ModelProviders.Clients;
using Resources;
using Serilog;

/// <summary>
/// LD-5: the words of an update and each Life detail go to the model provider, and its answer becomes proposals. No Life
/// detail changes before an accept. The call runs with no transaction open.
/// </summary>
public static class ProposeLifeDetailUpdate
{
    public const string NoModelProviderMessage = "No model provider is active, so Recall cannot read your update. Ask an Admin to connect a model provider, pick a model, and make it active.";

    public sealed record Command(LifeDetailUpdateForCreationDto Dto) : IRequest<LifeDetailUpdateDto>;

    public sealed class Handler(AppDbContext dbContext, IModelProviderClient client, ApiKeyProtector keys) : IRequestHandler<Command, LifeDetailUpdateDto>
    {
        private const string Field = LifeDetailPrompt.UpdateWordsField;

        private readonly ILogger _logger = Log.ForContext<Handler>();

        public async Task<LifeDetailUpdateDto> Handle(Command request, CancellationToken cancellationToken)
        {
            var owner = dbContext.RequireJournalOwner();
            dbContext.RequireJournalWriter();

            var details = await LifeDetailReads.DetailsAsync(dbContext, "life_details.update_words.details", cancellationToken);
            var text = LifeDetailPrompt.UpdateTextOf(request.Dto.Words, details);

            var provider = await dbContext.ModelProviders.AsNoTracking()
                .TagWithOperationCallSite("life_details.update_words.provider")
                .ActiveFirst()
                .FirstOrDefaultAsync(cancellationToken);
            ValidationException.Must(provider is not null, Field, NoModelProviderMessage);
            if (keys.Read(provider!.ProtectedApiKey) is not ProtectedKeyRead.Readable key)
                throw new ValidationException(Field, "The server cannot read the key of the model provider. Ask an Admin to enter the key again.");

            var reply = await client.CompleteAsync(new ModelEndpoint(provider.Kind, provider.BaseUrl, key.ApiKey), provider.Model!, LifeDetailPrompt.UpdateInstructions, text, cancellationToken);
            if (reply is ProviderReply<string>.Failed { Failure: var failure })
            {
                Activity.Current?.SetTag("app.life_detail.update.failure", failure.Kind.ToString());
                _logger.Here().Warning("Life detail update: the model provider failed, {ProviderFailureKind} with status {ProviderStatusCode}", failure.Kind, failure.StatusCode);
                throw new ValidationException(Field, MessageOf(failure.Kind));
            }

            var changes = LifeDetailAnswer.Parse(((ProviderReply<string>.Answered)reply).Value, details.Select(d => d.Id).ToList());
            if (changes is null)
            {
                Activity.Current?.SetTag("app.life_detail.update.failure", nameof(ProviderFailureKind.BadOutput));
                _logger.Here().Warning("Life detail update: the model provider sent an answer that is not an object of changes");
                throw new ValidationException(Field, MessageOf(ProviderFailureKind.BadOutput));
            }

            var added = await LifeDetailProposals.StoreAsync(dbContext, owner, null, changes, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);

            // An update makes 0 to 10 proposals. The span names the first, and the count tells whether there are more.
            Activity.Current?.SetTag("app.life_detail_proposal_id", added.Count > 0 ? added[0].Id : null);
            Activity.Current?.SetTag("app.life_detail.update.proposals", added.Count);
            _logger.Here().Information("Life detail update made {ProposalCount} proposals", added.Count);
            return new LifeDetailUpdateDto { Proposals = await LifeDetailReads.ProposalDtosAsync(dbContext, added, cancellationToken) };
        }

        private static string MessageOf(ProviderFailureKind kind) => kind switch
        {
            ProviderFailureKind.Refused => "The model provider refused the update. Ask an Admin to test the connection to the model provider.",
            ProviderFailureKind.BadOutput => "The model provider sent an answer that Recall cannot use. Send the update again, or ask an Admin to pick a stronger model.",
            _ => "The model provider did not answer. Send the update again in a few minutes.",
        };
    }
}

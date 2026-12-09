namespace Recall.Server.Databases.EntityConfigurations;

using System.Text.Json;
using System.Text.Json.Serialization;
using Domain;
using Domain.People;
using Domain.Sessions;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

public sealed partial class PersonProposalListConverter()
    : ValueConverter<IReadOnlyList<PersonProposal>, string>(
        list => JsonSerializer.Serialize(list, ProposalJson.Default.IReadOnlyListPersonProposal),
        json => JsonSerializer.Deserialize(json, ProposalJson.Default.ListPersonProposal) ?? new List<PersonProposal>())
{
    // SQLite does not hold a text to its length, so a list longer than this still saves.
    public const int ColumnMaxLength = Proposals * (EscapedLabelLength + FieldNamesLength + (MatchesOfAProposal * QuotedIdLength));

    private const int Proposals = 10;
    private const int EscapedLabelLength = Person.LabelMaxLength * 6;
    private const int FieldNamesLength = 100;
    private const int MatchesOfAProposal = 10;
    private const int QuotedIdLength = EntityId.MaxLength + 3;

    public static readonly ValueComparer<IReadOnlyList<PersonProposal>> Comparer = new(
        (left, right) => left!.SequenceEqual(right!),
        list => list.Aggregate(0, (hash, proposal) => HashCode.Combine(hash, proposal.GetHashCode())),
        list => list.ToList());

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(IReadOnlyList<PersonProposal>))]
    [JsonSerializable(typeof(List<PersonProposal>))]
    private sealed partial class ProposalJson : JsonSerializerContext;
}

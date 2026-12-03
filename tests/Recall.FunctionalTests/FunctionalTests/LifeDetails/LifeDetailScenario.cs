namespace Recall.FunctionalTests.FunctionalTests.LifeDetails;

using System.Net;
using System.Net.Http.Json;
using Recall.Server.Domain.LifeDetails.Dtos;
using Shouldly;
using TestUtilities;

/// <summary>The calls of the Life details page, each with the status that a working call gives.</summary>
internal static class LifeDetailScenario
{
    public static async Task<LifeDetailDto> AddLifeDetailAsync(this HttpClient client, string text)
    {
        var added = await client.PostAsJsonAsync(ApiRoutes.LifeDetails.Root, new { text });
        added.StatusCode.ShouldBe(HttpStatusCode.Created, await added.Content.ReadAsStringAsync());
        return (await added.Content.ReadFromJsonAsync<LifeDetailDto>()).ShouldNotBeNull();
    }

    public static async Task<LifeDetailsDto> LifeDetailsAsync(this HttpClient client)
        => (await client.GetFromJsonAsync<LifeDetailsDto>(ApiRoutes.LifeDetails.Root)).ShouldNotBeNull();

    public static async Task<LifeDetailUpdateDto> ProposeUpdateAsync(this HttpClient client, string words)
    {
        var proposed = await client.PostAsJsonAsync(ApiRoutes.LifeDetails.Updates, new { words });
        proposed.StatusCode.ShouldBe(HttpStatusCode.OK, await proposed.Content.ReadAsStringAsync());
        return (await proposed.Content.ReadFromJsonAsync<LifeDetailUpdateDto>()).ShouldNotBeNull();
    }

    public static Task<HttpResponseMessage> AcceptAsync(this HttpClient client, string proposalId, string? text = null)
        => client.PostAsJsonAsync(ApiRoutes.LifeDetails.Accept(proposalId), new { text });

    /// <summary>The answer of a Cleanup that keeps the words and proposes these changes to the Life details.</summary>
    public static string CleanupReplyWith(string words, params object[] lifeDetailChanges)
        => System.Text.Json.JsonSerializer.Serialize(new
        {
            cleanedMarkdown = words,
            synopsis = "A day.",
            topicSuggestions = Array.Empty<string>(),
            peopleProposal = Array.Empty<string>(),
            moodSuggestions = Array.Empty<string>(),
            lifeDetailChanges,
        });
}

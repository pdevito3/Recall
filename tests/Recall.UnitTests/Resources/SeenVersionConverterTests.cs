namespace Recall.UnitTests.Resources;

using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Recall.Server.Domain;
using Recall.Server.Resources.Entrypoints.Http;
using Shouldly;

public class SeenVersionConverterTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Test]
    [Arguments("""{"version":7}""")]
    [Arguments("""{"version":"7"}""")]
    [Arguments("""{"version":"07"}""")]
    public void a_seen_version_reads_a_number_as_a_uint_does(string body)
    {
        // Act
        var seen = JsonSerializer.Deserialize<WithSeenVersion>(body, Web)!;

        // Assert
        JsonSerializer.Deserialize<WithUint>(body, Web)!.Version.ShouldBe(7u);
        seen.Version.Matches(7).ShouldBeTrue();
        seen.Version.Matches(8).ShouldBeFalse();
    }

    [Test]
    [Arguments("""{"version":-1}""")]
    [Arguments("""{"version":4294967296}""")]
    [Arguments("""{"version":1.5}""")]
    [Arguments("""{"version":1.2.3}""")]
    [Arguments("""{"version":"x"}""")]
    [Arguments("""{"version":" 7"}""")]
    [Arguments("""{"version":"+7"}""")]
    [Arguments("""{"version":null}""")]
    [Arguments("""{"version":true}""")]
    [Arguments("""{"version":{}}""")]
    [Arguments("""{}""")]
    public void a_seen_version_that_a_uint_refuses_gets_the_400_of_a_uint(string body)
    {
        // Act
        var seen = ErrorsOf<WithSeenVersion>(body);

        // Assert
        seen.ShouldBe(ErrorsOf<WithUint>(body));
        seen.ShouldStartWith("version=");
    }

    [Test]
    public void a_seen_version_writes_the_number()
    {
        // Act & Assert
        JsonSerializer.Serialize(new WithSeenVersion { Version = 7 }, Web).ShouldBe("""{"version":7}""");
    }

    private static string ErrorsOf<T>(string body)
    {
        var exception = new BadHttpRequestException(
            "Failed to read parameter \"T dto\" from the request body as JSON.",
            Should.Throw<JsonException>(() => JsonSerializer.Deserialize<T>(body, Web)));
        var errors = BindingProblem.ErrorsFor(exception).Select(error => $"{error.Key}={string.Join(",", error.Value)}");
        return $"{string.Join(";", errors)} | {BindingProblem.DetailFor(exception)}";
    }

    private sealed record WithUint
    {
        public required uint Version { get; init; }
    }

    private sealed record WithSeenVersion
    {
        public required SeenVersion Version { get; init; }
    }
}

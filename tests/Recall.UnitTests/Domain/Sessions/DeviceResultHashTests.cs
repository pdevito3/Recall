namespace Recall.UnitTests.Domain.Sessions;

using Recall.Server.Domain.LifeDetails;
using Recall.Server.Domain.Sessions.Cleanup;
using Recall.Server.Domain.Sessions.Features;
using Shouldly;

public class DeviceResultHashTests
{
    // RecordCleanupResult on origin/main f81311b5 stored this hash for this result. A device that sends the result again after a
    // deploy must find it, so the hash of a result never changes.
    private const string HashOnMain = "a8e4c372f6e7d1f798560e1cc4cb24a5ead4a678065ff95570b35ac3cede1ab9";

    [Test]
    [Property("Rule", "SES-42")]
    public void a_device_result_has_the_hash_that_an_older_server_stored_for_it()
    {
        // Arrange
        var output = CleanupOutput.Checked("Lunch with Ann at the café.", "I'm full.", ["work"], ["Ann"], ["Calm"], new LifeDetailReading.NotRead()).ShouldNotBeNull();

        // Act
        var hash = RecordCleanupResult.DeviceResultHashOf(output, baseRawRevision: 1, baseCleanedRevision: 0);

        // Assert
        hash.ShouldBe(HashOnMain);
    }
}

namespace Recall.IntegrationTests.FeatureTests.Corrections;

using Microsoft.EntityFrameworkCore;
using Recall.IntegrationTests.Databases;
using Recall.Server.Domain;
using Recall.Server.Domain.Corrections;
using Recall.Server.Domain.Corrections.Dtos;
using Recall.Server.Domain.Corrections.Features;
using Recall.SharedTestHelpers.EntityGraphs;
using Recall.SharedTestHelpers.Utilities;
using Shouldly;

/// <summary>
/// An add with an ID that the device made runs again when a rival add of the same ID commits after its replay check. The run
/// again finds the row of the rival and answers as a repeat. See <c>docs/backend/concurrency.md</c>.
/// </summary>
public class CorrectionRaceTests : TestBase
{
    [Test]
    public async Task correction_add_that_a_rival_add_of_the_same_id_beat_after_the_replay_check_runs_again_and_gives_the_rival_correction()
    {
        // Arrange
        await new TestingServiceScope().StartGraph(out _)
            .AddTenant(out var tenant)
            .AddUser(out var owner)
            .Under(tenant)
            .BuildAsync();
        var pause = PauseAtQuery.After("corrections.add.replay");
        await using var services = pause.BuildServices();
        var underTest = new TestingServiceScope(services);
        var rival = new TestingServiceScope();
        underTest.SetUserWithDefaults(identifier: owner.Identifier);
        rival.SetUserWithDefaults(identifier: owner.Identifier);
        var dto = new CorrectionForCreationDto { Id = EntityId.New(Correction.IdPrefix), CanonicalTerm = "Anna", Mishearings = ["Ana"], HardReplace = false };

        // Act
        var add = underTest.SendAsync(new AddCorrection.Command(dto));
        await pause.ReachedAsync();
        var first = await rival.SendAsync(new AddCorrection.Command(dto with { CanonicalTerm = "Anne" }));
        pause.Release();

        // Assert
        var replay = await add;
        first.IsNew.ShouldBeTrue();
        replay.IsNew.ShouldBeFalse();
        replay.Correction.Id.ShouldBe(dto.Id);
        replay.Correction.CanonicalTerm.ShouldBe("Anne");
        var stored = await rival.ExecuteDbContextAsync(db => db.Corrections.AsNoTracking().Where(c => c.Id == dto.Id).ToListAsync());
        stored.ShouldHaveSingleItem().CanonicalTerm.ShouldBe("Anne");
    }
}

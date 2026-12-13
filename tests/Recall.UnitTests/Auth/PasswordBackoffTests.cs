namespace Recall.UnitTests.Auth;

using System.Net;
using Microsoft.Extensions.Time.Testing;
using Recall.Server.Auth;
using Shouldly;

public sealed class PasswordBackoffTests
{
    private static readonly IPAddress Address = IPAddress.Parse("192.0.2.1");

    [Test]
    [Property("Rule", "PWD-12")]
    public void above_the_cap_the_pairs_with_the_oldest_wrong_try_go_and_the_newest_stay()
    {
        // Arrange
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 21, 10, 0, 0, TimeSpan.Zero));
        var backoff = new PasswordBackoff(clock);
        for (var i = 0; i < PasswordBackoff.FreeTries; i++)
            backoff.NoteWrong("oldest", Address);

        // Act
        for (var i = 0; i < PasswordBackoff.MaxPairs; i++)
        {
            clock.Advance(TimeSpan.FromMilliseconds(1));
            backoff.NoteWrong($"made-up-{i}", Address);
        }

        for (var i = 0; i < PasswordBackoff.FreeTries; i++)
            backoff.NoteWrong("newest", Address);

        // Assert
        backoff.Count.ShouldBeLessThanOrEqualTo(PasswordBackoff.MaxPairs);
        backoff.WaitLeft("oldest", Address).ShouldBeNull();
        backoff.WaitLeft("NEWEST", Address).ShouldNotBeNull();
    }

    [Test]
    [Property("Rule", "PWD-12")]
    public void a_long_typed_name_keys_its_pair_as_a_short_one_does()
    {
        // Arrange
        var backoff = new PasswordBackoff(new FakeTimeProvider());
        var longName = new string('a', 100_000);

        // Act
        for (var i = 0; i < PasswordBackoff.FreeTries; i++)
            backoff.NoteWrong(longName, Address);

        // Assert
        backoff.Count.ShouldBe(1);
        backoff.WaitLeft(longName.ToUpperInvariant(), Address).ShouldNotBeNull();
        backoff.WaitLeft(longName, IPAddress.Parse("192.0.2.2")).ShouldBeNull();
    }

    [Test]
    [Property("Rule", "PWD-24")]
    public void the_wrong_tries_of_one_browser_make_it_wait_at_each_address_and_leave_another_browser_free()
    {
        // Arrange
        var backoff = new PasswordBackoff(new FakeTimeProvider(new DateTimeOffset(2026, 11, 21, 10, 0, 0, TimeSpan.Zero)));
        for (var i = 0; i < PasswordBackoff.FreeTries; i++)
            backoff.NoteWrong("ada", IPAddress.Parse($"192.0.2.{i + 10}"), "browser-a");

        // Act
        var sameBrowser = backoff.WaitLeft("ada", IPAddress.Parse("198.51.100.1"), "browser-a");
        var otherBrowser = backoff.WaitLeft("ada", IPAddress.Parse("198.51.100.1"), "browser-b");
        var noBrowser = backoff.WaitLeft("ada", IPAddress.Parse("198.51.100.1"));

        // Assert
        sameBrowser.ShouldBe(PasswordBackoff.FirstWait);
        otherBrowser.ShouldBeNull();
        noBrowser.ShouldBeNull();
    }
}

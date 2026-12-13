namespace Recall.FunctionalTests.Auth;

using Shouldly;

public partial class NoProviderBootTests
{
    [Test]
    [Arguments("nas.example.ts.net", "nas.example.ts.net")]
    [Arguments("172.16.0.0/12;172.26.0.1/33", "172.26.0.1/33")]
    public async Task a_trusted_proxy_that_is_not_an_address_or_a_network_stops_the_boot_with_the_setting_and_the_entry_named(string value, string badEntry)
    {
        // Arrange
        await using var server = await ServerProcess.LaunchAsync(null, new Dictionary<string, string> { ["TrustedProxies"] = value });
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));

        // Act
        await server.WaitForExitAsync(limit.Token);

        // Assert
        server.ExitCode.ShouldBe(1);
        server.Output.ShouldContain("TrustedProxies");
        server.Output.ShouldContain($"'{badEntry}'");
    }
}

namespace Recall.UnitTests.Resources.Extensions;

using System.Net;
using Recall.Server.Resources.Extensions;
using Shouldly;

public class TrustedProxiesTests
{
    [Test]
    [Arguments(null, "")]
    [Arguments("", "")]
    [Arguments(" ; ", "")]
    [Arguments("172.26.0.1", "172.26.0.1/32")]
    [Arguments("172.16.0.0/12", "172.16.0.0/12")]
    [Arguments(" 172.16.0.0/12 ; 192.168.65.1 ;", "172.16.0.0/12 192.168.65.1/32")]
    [Arguments("fd7a:115c:a1e0::/48", "fd7a:115c:a1e0::/48")]
    [Arguments("::1", "::1/128")]
    [Arguments("0.0.0.0/0", "0.0.0.0/0")]
    public void a_list_of_addresses_and_networks_parses_to_its_networks(string? value, string networks)
    {
        // Act
        var parsed = TrustedProxies.TryParse(value, out var proxies, out var badEntry);

        // Assert
        parsed.ShouldBeTrue();
        badEntry.ShouldBeNull();
        string.Join(' ', proxies!.Networks).ShouldBe(networks);
    }

    [Test]
    [Arguments("nas.example.ts.net", "nas.example.ts.net")]
    [Arguments("172.16.0.0/33", "172.16.0.0/33")]
    [Arguments("172.26.0.1/12", "172.26.0.1/12")]
    [Arguments("172.16.0.0/", "172.16.0.0/")]
    [Arguments("172.16.0.0/+12", "172.16.0.0/+12")]
    [Arguments("172.16.0.0/12/1", "172.16.0.0/12/1")]
    [Arguments("10.1", "10.1")]
    [Arguments("010.0.0.1", "010.0.0.1")]
    [Arguments("1", "1")]
    [Arguments("fd7a:115c:a1e0::/129", "fd7a:115c:a1e0::/129")]
    [Arguments("172.16.0.0/12, 10.0.0.0/8", "172.16.0.0/12, 10.0.0.0/8")]
    [Arguments("10.0.0.0/8;nas;192.168.1.1", "nas")]
    public void an_entry_that_is_not_an_address_or_a_network_is_refused_by_name(string value, string bad)
    {
        // Act
        var parsed = TrustedProxies.TryParse(value, out var proxies, out var badEntry);

        // Assert
        parsed.ShouldBeFalse();
        proxies.ShouldBeNull();
        badEntry.ShouldBe(bad);
    }

    [Test]
    [Arguments("172.26.0.1", true)]
    [Arguments("::ffff:172.26.0.1", true)]
    [Arguments("172.32.0.1", false)]
    [Arguments("::ffff:172.32.0.1", false)]
    [Arguments("fd7a:115c:a1e0::1", true)]
    [Arguments("fd7a:115c:a1e1::1", false)]
    public void a_network_holds_its_peers_also_an_ipv4_peer_of_a_dual_stack_socket(string peer, bool held)
    {
        // Arrange
        TrustedProxies.TryParse("172.16.0.0/12;fd7a:115c:a1e0::/48", out var proxies, out _).ShouldBeTrue();

        // Act
        var holds = proxies!.Hold(IPAddress.Parse(peer));

        // Assert
        holds.ShouldBe(held);
    }
}

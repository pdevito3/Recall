namespace Recall.Server.Auth;

using System.Net;
using System.Net.Sockets;

/// <summary>
/// One bucket for each client address, so that a stranger who floods a login route blocks only that stranger. The address is
/// that of the connection, which the forwarded headers middleware sets only from a proxy in <c>TrustedProxies</c>.
/// </summary>
public static class ConnectionAddress
{
    private const int NetworkBytesOfIpv6 = 8;

    // Tailscale gives each device one address in this range, and a device cannot send from another, so one address is one device.
    private static readonly IPNetwork Tailnet = IPNetwork.Parse("fd7a:115c:a1e0::/48");

    public static string BucketOf(IPAddress? address)
    {
        if (address is null)
            return "no-address";
        if (address.IsIPv4MappedToIPv6)
            return address.MapToIPv4().ToString();
        if (address.AddressFamily != AddressFamily.InterNetworkV6 || Tailnet.Contains(address))
            return address.ToString();

        // One person gets at least a /64, and can use each address in it.
        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, NetworkBytesOfIpv6, bytes.Length - NetworkBytesOfIpv6);
        return new IPAddress(bytes).ToString();
    }
}

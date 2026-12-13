namespace Recall.Server.Resources.Extensions;

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

/// <summary>
/// The setting <c>TrustedProxies</c>: the addresses and CIDR networks of the reverse proxies in front of the Server, with <c>;</c>
/// between two entries. The Server reads X-Forwarded-For and X-Forwarded-Proto only from a peer in these networks, because a
/// client can write any value in them, and the limits of login starts and password tries count the client address (ADR 0024).
/// </summary>
public sealed class TrustedProxies
{
    public const string SettingName = "TrustedProxies";

    private TrustedProxies(IReadOnlyList<IPNetwork> networks) => Networks = networks;

    public IReadOnlyList<IPNetwork> Networks { get; }

    /// <exception cref="InvalidOperationException">An entry is not an IP address or a CIDR network. The message names the entry.</exception>
    public static TrustedProxies From(IConfiguration configuration)
        => TryParse(configuration[SettingName], out var proxies, out var badEntry)
            ? proxies
            : throw new InvalidOperationException(
                $"{SettingName} has '{badEntry}', which is not an IP address or a CIDR network such as 172.16.0.0/12. Put ';' between two entries.");

    public static bool TryParse(string? value, [NotNullWhen(true)] out TrustedProxies? proxies, [NotNullWhen(false)] out string? badEntry)
    {
        List<IPNetwork> networks = [];
        foreach (var entry in (value ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (NetworkOf(entry) is not { } network)
            {
                (proxies, badEntry) = (null, entry);
                return false;
            }

            networks.Add(network);
        }

        (proxies, badEntry) = (new TrustedProxies(networks), null);
        return true;
    }

    public bool Hold(IPAddress peer)
        => Networks.Any(network => network.Contains(peer));

    private static IPNetwork? NetworkOf(string entry)
    {
        var parts = entry.Split('/', 2);
        if (AddressOf(parts[0]) is not { } address)
            return null;

        var bits = address.AddressFamily == AddressFamily.InterNetwork ? 32 : 128;
        if (parts.Length == 1)
            return new IPNetwork(address, bits);

        // A network such as 172.26.0.1/12 has bits past its prefix, so it is refused, not read as the wider 172.16.0.0/12.
        return int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var prefix)
            && prefix <= bits
            && IPNetwork.TryParse(entry, out var network)
            && network.BaseAddress.Equals(address)
                ? network
                : null;
    }

    /// <summary>
    /// The parse of .NET also takes short IPv4 forms, such as <c>10.1</c> for 10.0.0.1 and <c>010.0.0.1</c> for 8.0.0.1, so an IPv4
    /// address must be the four plain numbers that it prints as.
    /// </summary>
    private static IPAddress? AddressOf(string text)
        => IPAddress.TryParse(text, out var address)
           && (address.AddressFamily == AddressFamily.InterNetworkV6 || address.ToString() == text)
            ? address
            : null;
}

using System.Net;

namespace EventViewerX;

/// <summary>Compares and writes addresses the same way everywhere.</summary>
internal static class EventAddress {
    /// <summary>One spelling for each address: IPv6 can write the same one in several ways, and also holds IPv4 addresses.</summary>
    internal static string Normalize(string address) =>
        address.IndexOf(':') < 0 || !IPAddress.TryParse(address, out IPAddress? parsed) ? address : Unmap(parsed).ToString();

    /// <summary>Returns the IPv4 address that Windows recorded as ::ffff:10.0.0.5.</summary>
    internal static IPAddress Unmap(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}

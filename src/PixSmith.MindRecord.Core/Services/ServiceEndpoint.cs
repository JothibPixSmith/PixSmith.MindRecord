using System.Net;
using System.Net.Sockets;
using PixSmith.MindRecord.Core.Results;

namespace PixSmith.MindRecord.Core.Services;

/// <summary>
/// The base URL of an OpenAI-compatible API, e.g. https://api.openai.com/v1 or
/// http://192.168.1.20:8000/v1. Plain http:// is allowed for home servers, but carries a
/// <see cref="SecurityWarning"/> that the app must show.
/// </summary>
public sealed class ServiceEndpoint
{
    private static readonly string[] LocalHostSuffixes = [".local", ".lan", ".home", ".home.arpa", ".internal", ".localdomain"];

    private ServiceEndpoint(Uri baseUri)
    {
        BaseUri = baseUri;
        IsLocalNetwork = IsLocalHost(baseUri);
    }

    /// <summary>Always ends with "/", so relative paths resolve beneath it.</summary>
    public Uri BaseUri { get; }

    public bool IsEncrypted => BaseUri.Scheme == Uri.UriSchemeHttps;

    /// <summary>The host looks like it is on a home or private network (a hint, not a guarantee).</summary>
    public bool IsLocalNetwork { get; }

    public string? SecurityWarning
    {
        get
        {
            if (IsEncrypted)
            {
                return null;
            }

            if (IsLocalNetwork)
            {
                return "This connection is not encrypted (http://). Anyone on the same network can read the recording, the transcript and the API key. Use it only on a network you trust.";
            }

            return "This connection is not encrypted (http://) and the server does not look like it is on your home network. The recording, the transcript and the API key will cross the internet in plain text.";
        }
    }

    public static Result<ServiceEndpoint> Create(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return Error.Permanent(ErrorCodes.InvalidEndpoint, "Enter the server's address, e.g. https://api.openai.com/v1.");
        }

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
        {
            return Error.Permanent(ErrorCodes.InvalidEndpoint, $"\"{url}\" is not a valid address.");
        }

        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
        {
            return Error.Permanent(ErrorCodes.InvalidEndpoint, "The address must start with https:// or http://.");
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return Error.Permanent(ErrorCodes.InvalidEndpoint, "Don't put a user name or password in the address; enter the API key in its own field.");
        }

        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
        {
            return Error.Permanent(ErrorCodes.InvalidEndpoint, "The address must not contain ? or #.");
        }

        var builder = new UriBuilder(uri);
        if (!builder.Path.EndsWith('/'))
        {
            builder.Path += "/";
        }

        return new ServiceEndpoint(builder.Uri);
    }

    /// <summary>Resolves a path such as "chat/completions" beneath the base URL.</summary>
    public Uri Resolve(string relativePath)
    {
        return new Uri(BaseUri, relativePath.TrimStart('/'));
    }

    public override string ToString()
    {
        return BaseUri.ToString();
    }

    private static bool IsLocalHost(Uri uri)
    {
        var host = uri.IdnHost;
        if (uri.IsLoopback)
        {
            return true;
        }

        if (IPAddress.TryParse(host.Trim('[', ']'), out var address))
        {
            return IsPrivateAddress(address);
        }

        // A single-label name ("nas", "whisper") only resolves on the local network.
        if (!host.Contains('.'))
        {
            return true;
        }

        return LocalHostSuffixes.Any(suffix => host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsPrivateAddress(IPAddress address)
    {
        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6UniqueLocal;
        }

        var b = address.GetAddressBytes();
        return b[0] == 10
            || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
            || (b[0] == 192 && b[1] == 168)
            || (b[0] == 169 && b[1] == 254)
            || (b[0] == 100 && b[1] >= 64 && b[1] <= 127); // carrier-grade NAT, also used by Tailscale
    }
}

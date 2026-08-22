using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace Xslt.XPath.Security;

/// <summary>SEC7: HTTP(S) reads under a <see cref="UriPolicy"/>: manual redirects with every hop checked again, private/loopback/link-local/metadata addresses blocked on the connected address, per-read timeout and size cap. No proxy, no automatic redirects.</summary>
internal static class NetworkFetcher
{
    private const int MaxNetworkBytes = 50 * 1024 * 1024;   // buffer cap of the shared clients; the policy's MaxBytes can only lower the effective limit

    // Two shared clients (created on first use): one that refuses private addresses at connect time and one that does not (DenyPrivateAddresses = false).
    private static readonly Lazy<HttpClient> Guarded = new(() => Create(true));
    private static readonly Lazy<HttpClient> Open = new(() => Create(false));

    private static HttpClient Create(bool guard)
    {
        var handler = new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false };
        if (guard) handler.ConnectCallback = GuardedConnect;
        return new HttpClient(handler, true) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = MaxNetworkBytes };
    }

    private static async ValueTask<Stream> GuardedConnect(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct).ConfigureAwait(false);
        Exception? last = null;
        bool blocked = false;
        foreach (var a in addresses)
        {
            if (IsBlocked(a)) { blocked = true; continue; }
            var socket = new Socket(a.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(a, context.DnsEndPoint.Port), ct).ConfigureAwait(false);
                if (socket.RemoteEndPoint is IPEndPoint remote && IsBlocked(remote.Address)) { socket.Dispose(); blocked = true; continue; }
                return new NetworkStream(socket, true);
            }
            catch (Exception e) { socket.Dispose(); last = e; }
        }
        if (last == null && blocked) throw new AccessDeniedException($"'{context.DnsEndPoint.Host}' resolves to a loopback, private, link-local or metadata address");
        throw last ?? new HttpRequestException($"'{context.DnsEndPoint.Host}' cannot be resolved");
    }

    /// <summary>Loopback, unspecified, private (RFC 1918, shared 100.64/10, ULA), link-local (also the cloud metadata address), multicast and reserved addresses.</summary>
    internal static bool IsBlocked(IPAddress a)
    {
        if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
        if (IPAddress.IsLoopback(a)) return true;
        var b = a.GetAddressBytes();
        if (a.AddressFamily == AddressFamily.InterNetwork)
            return b[0] == 0 || b[0] == 10 || b[0] >= 224
                || b[0] == 100 && b[1] >= 64 && b[1] <= 127
                || b[0] == 169 && b[1] == 254
                || b[0] == 172 && b[1] >= 16 && b[1] <= 31
                || b[0] == 192 && (b[1] == 168 || b[1] == 0 && b[2] == 0)
                || b[0] == 198 && (b[1] == 18 || b[1] == 19);
        if (a.AddressFamily != AddressFamily.InterNetworkV6) return true;
        if (a.IsIPv6LinkLocal || a.IsIPv6SiteLocal || a.IsIPv6Multicast || a.Equals(IPAddress.IPv6None) || a.Equals(IPAddress.IPv6Any)) return true;
        if ((b[0] & 0xFE) == 0xFC) return true;   // fc00::/7 unique local (includes the fd00:ec2::254 metadata address)
        if (b[0] == 0x20 && b[1] == 0x02) return IsBlocked(new IPAddress(new[] { b[2], b[3], b[4], b[5] }));   // 6to4
        if (b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xFF && b[3] == 0x9B) return IsBlocked(new IPAddress(new[] { b[12], b[13], b[14], b[15] }));   // NAT64
        return false;
    }

    private static bool IsRedirect(HttpStatusCode c) => c is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

    /// <summary>Reads <paramref name="uri"/> (already allowed by <paramref name="scope"/>); null when it cannot be retrieved or exceeds the size cap. Policy violations (a redirect that is not allowed, a blocked address) throw <see cref="AccessDeniedException"/>.</summary>
    public static Stream? Fetch(AccessScope scope, Uri uri)
    {
        var rules = scope.Policy.Read;
        var client = (rules.DenyPrivateAddresses ? Guarded : Open).Value;
        var budget = scope.Budget;   // SEC12 (F9): null without a limit, then the read is bounded by the policy timeout only
        using var cts = budget != null && budget.Token.CanBeCanceled ? CancellationTokenSource.CreateLinkedTokenSource(budget.Token) : new CancellationTokenSource();
        long ms = (long)Math.Min(rules.Timeout.TotalMilliseconds, budget?.MillisecondsLeft ?? long.MaxValue);
        cts.CancelAfter(TimeSpan.FromMilliseconds(Math.Min(ms, int.MaxValue - 1)));
        try
        {
            var current = uri;
            for (int hop = 0; ; hop++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, current);
                using var response = client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token).GetAwaiter().GetResult();
                if (IsRedirect(response.StatusCode))
                {
                    if (response.Headers.Location is not { } location) return null;
                    var next = location.IsAbsoluteUri ? location : new Uri(current, location);
                    if (next.Scheme is not ("http" or "https")) throw new AccessDeniedException($"'{current}' redirects to '{next}', which is not a network resource");
                    if (hop >= rules.MaxRedirects) throw new AccessDeniedException($"'{uri}' redirects more than {rules.MaxRedirects} time(s)");
                    if (!rules.FollowCrossHostRedirects && !string.Equals(next.IdnHost, current.IdnHost, StringComparison.OrdinalIgnoreCase))
                        throw new AccessDeniedException($"'{current}' redirects to another host ('{next}'), which the security policy does not allow");
                    if (current.Scheme == "https" && next.Scheme != "https") throw new AccessDeniedException($"'{current}' redirects from https to '{next}'");
                    if (scope.DenyRead(next) is { } reason) throw new AccessDeniedException($"redirect to '{next}': {reason}");
                    current = next;
                    continue;
                }
                response.EnsureSuccessStatusCode();
                long cap = Math.Min(MaxNetworkBytes, rules.MaxBytes);
                if (response.Content.Headers.ContentLength > cap) return null;
                var buffer = new MemoryStream();
                using (var s = response.Content.ReadAsStream(cts.Token))
                {
                    var chunk = new byte[81920];
                    int n;
                    while ((n = s.ReadAsync(chunk, 0, chunk.Length, cts.Token).GetAwaiter().GetResult()) > 0)
                    {
                        buffer.Write(chunk, 0, n);
                        if (buffer.Length > cap) return null;
                    }
                }
                buffer.Position = 0;
                return buffer;
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
        {
            budget?.Poll();   // the run was cancelled or its wall clock ran out: XSEC0004 / XSEC0003 instead of an unreadable resource
            if (AccessDenial.Find(e) is { } denied) throw denied;
            return null;
        }
    }
}

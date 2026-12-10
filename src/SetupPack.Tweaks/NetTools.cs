using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace SetupPack.Tweaks;

public sealed record DnsProvider(string Id, string Name, string Primary, string? Secondary);

public sealed record DnsResult(DnsProvider Provider, double AvgMs, double BestMs, int Failed, int Total)
{
    public bool Usable => Failed < Total;

    public double SuccessRate => Total == 0 ? 0 : (Total - Failed) * 100.0 / Total;
}

public sealed record PingResult(string Host, double AvgMs, double MinMs, double MaxMs, double JitterMs, double LossPercent, int Sent);

public sealed record SpeedResult(double Mbps, long Bytes, TimeSpan Elapsed);

/// <summary>Real network measurements: DNS resolve time per server, ICMP latency, download speed.</summary>
public static class NetTools
{
    public static IReadOnlyList<DnsProvider> Providers { get; } =
    [
        new("cloudflare", "Cloudflare", "1.1.1.1", "1.0.0.1"),
        new("google", "Google", "8.8.8.8", "8.8.4.4"),
        new("quad9", "Quad9", "9.9.9.9", "149.112.112.112"),
        new("adguard", "AdGuard", "94.140.14.14", "94.140.15.15"),
        new("opendns", "OpenDNS", "208.67.222.222", "208.67.220.220"),
    ];

    /// <summary>Popular domains: the resolver's own cache answers them, so the measured time is the network latency to that DNS server.</summary>
    public static IReadOnlyList<string> TestDomains { get; } = ["google.com", "youtube.com", "steampowered.com", "riotgames.com", "discord.com", "microsoft.com", "cloudflare.com", "github.com"];

    public static IReadOnlyList<(string Name, string Host)> GameHosts { get; } =
    [
        ("Cloudflare", "1.1.1.1"),
        ("Google", "8.8.8.8"),
        ("Steam (Valve)", "store.steampowered.com"),
        ("Riot Games", "riotgames.com"),
        ("Discord", "discord.com"),
        ("Epic Games", "epicgames.com"),
    ];

    /// <summary>The DNS servers Windows currently uses (first IPv4 per connected adapter).</summary>
    public static List<string> CurrentDnsServers() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().DnsAddresses)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => a.ToString())
            .Distinct()
            .ToList();

    public static async Task<List<DnsResult>> BenchmarkDnsAsync(IEnumerable<DnsProvider> providers, int rounds = 2, CancellationToken ct = default)
    {
        var results = new List<DnsResult>();
        foreach (var p in providers)
        {
            var times = new List<double>();
            var failed = 0;
            var total = 0;
            for (var r = 0; r < rounds; r++)
            {
                foreach (var d in TestDomains)
                {
                    total++;
                    var ms = await QueryAsync(p.Primary, d, ct: ct).ConfigureAwait(false);
                    if (ms is { } v)
                    {
                        times.Add(v);
                    }
                    else
                    {
                        failed++;
                    }
                }
            }

            results.Add(new DnsResult(p, times.Count == 0 ? double.MaxValue : times.Average(), times.Count == 0 ? double.MaxValue : times.Min(), failed, total));
        }

        return results.OrderByDescending(x => x.Usable).ThenBy(x => x.AvgMs).ToList();
    }

    /// <summary>Sends one DNS A query over UDP and returns the round-trip time in ms, or null on timeout/error.</summary>
    public static async Task<double?> QueryAsync(string server, string domain, int timeoutMs = 2000, CancellationToken ct = default)
    {
        using var udp = new UdpClient(AddressFamily.InterNetwork);
        var id = (ushort)Random.Shared.Next(1, ushort.MaxValue);
        var packet = BuildQuery(id, domain);
        var sw = Stopwatch.StartNew();
        try
        {
            await udp.SendAsync(packet, new IPEndPoint(IPAddress.Parse(server), 53), ct).ConfigureAwait(false);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(timeoutMs);
            var resp = await udp.ReceiveAsync(timeout.Token).ConfigureAwait(false);
            sw.Stop();
            return IsValidResponse(resp.Buffer, id) ? sw.Elapsed.TotalMilliseconds : null;
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException)
        {
            ct.ThrowIfCancellationRequested();
            return null;
        }
    }

    /// <summary>Standard DNS query: header (id, RD flag, 1 question) + QNAME + QTYPE A + QCLASS IN.</summary>
    public static byte[] BuildQuery(ushort id, string domain)
    {
        var bytes = new List<byte> { (byte)(id >> 8), (byte)id, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var label in domain.TrimEnd('.').Split('.'))
        {
            bytes.Add((byte)label.Length);
            bytes.AddRange(System.Text.Encoding.ASCII.GetBytes(label));
        }

        bytes.AddRange(new byte[] { 0, 0, 1, 0, 1 });
        return bytes.ToArray();
    }

    /// <summary>Same id, QR bit set, RCODE 0 (NOERROR).</summary>
    public static bool IsValidResponse(byte[] b, ushort id) =>
        b.Length >= 12 && ((b[0] << 8) | b[1]) == id && (b[2] & 0x80) != 0 && (b[3] & 0x0F) == 0;

    public static async Task<PingResult> PingAsync(string host, int count = 10, CancellationToken ct = default)
    {
        using var ping = new Ping();
        var times = new List<double>();
        for (var i = 0; i < count; i++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var reply = await ping.SendPingAsync(host, 2000).ConfigureAwait(false);
                if (reply.Status == IPStatus.Success)
                {
                    times.Add(reply.RoundtripTime);
                }
            }
            catch (PingException)
            {
            }

            await Task.Delay(150, ct).ConfigureAwait(false);
        }

        return Summarize(host, times, count);
    }

    /// <summary>Jitter = mean absolute difference between consecutive replies (RFC 3550 style).</summary>
    public static PingResult Summarize(string host, IReadOnlyList<double> times, int sent)
    {
        if (times.Count == 0)
        {
            return new PingResult(host, 0, 0, 0, 0, 100, sent);
        }

        var jitter = times.Count < 2 ? 0 : times.Zip(times.Skip(1), (a, b) => Math.Abs(b - a)).Average();
        return new PingResult(host, times.Average(), times.Min(), times.Max(), jitter, (sent - times.Count) * 100.0 / sent, sent);
    }

    /// <summary>Downloads test data from Cloudflare's speed endpoint and measures throughput.</summary>
    public static async Task<SpeedResult> DownloadSpeedAsync(HttpClient http, long bytes = 25_000_000, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        using var resp = await http.GetAsync($"https://speed.cloudflare.com/__down?bytes={bytes}", HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        await using var s = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var buf = new byte[81920];
        long total = 0;
        int n;
        while ((n = await s.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
        {
            total += n;
            progress?.Report(total * 100.0 / bytes);
        }

        sw.Stop();
        return new SpeedResult(total * 8 / 1_000_000.0 / sw.Elapsed.TotalSeconds, total, sw.Elapsed);
    }
}

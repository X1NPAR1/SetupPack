using FluentAssertions;
using Xunit.Abstractions;
using SetupPack.Tweaks;

namespace SetupPack.Tests;

public class NetToolsTests(ITestOutputHelper output)
{
    [Fact]
    public void Builds_standard_dns_query()
    {
        var q = NetTools.BuildQuery(0x1234, "example.com");
        q[0].Should().Be(0x12);
        q[1].Should().Be(0x34);
        q[2].Should().Be(0x01, "recursion desired");
        q[5].Should().Be(1, "one question");
        q.Skip(12).Take(8).Should().Equal(new byte[] { 7, (byte)'e', (byte)'x', (byte)'a', (byte)'m', (byte)'p', (byte)'l', (byte)'e' });
        q.TakeLast(5).Should().Equal(new byte[] { 0, 0, 1, 0, 1 });
    }

    [Fact]
    public void Validates_response_id_and_rcode()
    {
        NetTools.IsValidResponse([0x12, 0x34, 0x81, 0x80, 0, 1, 0, 1, 0, 0, 0, 0], 0x1234).Should().BeTrue();
        NetTools.IsValidResponse([0x12, 0x34, 0x81, 0x83, 0, 1, 0, 0, 0, 0, 0, 0], 0x1234).Should().BeFalse("NXDOMAIN");
        NetTools.IsValidResponse([0x99, 0x99, 0x81, 0x80, 0, 1, 0, 1, 0, 0, 0, 0], 0x1234).Should().BeFalse("other id");
    }

    [Fact]
    public void Ping_summary_with_jitter_and_loss()
    {
        var r = NetTools.Summarize("h", [10, 20, 10, 20], 5);
        r.AvgMs.Should().Be(15);
        r.JitterMs.Should().Be(10);
        r.LossPercent.Should().Be(20);
        NetTools.Summarize("h", [], 4).LossPercent.Should().Be(100);
    }

    [Fact]
    [Trait("Category", "RealMachine")]
    public async Task Real_dns_benchmark_ping_and_speed()
    {
        var dns = await NetTools.BenchmarkDnsAsync(NetTools.Providers, rounds: 1);
        dns.ForEach(d => output.WriteLine($"DNS {d.Provider.Name,-10} avg {d.AvgMs,6:0.0} ms  ok {d.SuccessRate:0}%"));
        dns.Should().Contain(d => d.Usable, "at least one public DNS must answer");
        output.WriteLine("current DNS: " + string.Join(", ", NetTools.CurrentDnsServers()));

        var p = await NetTools.PingAsync("1.1.1.1", 5);
        output.WriteLine($"ping 1.1.1.1 avg {p.AvgMs:0} ms jitter {p.JitterMs:0.0} loss {p.LossPercent:0}%");
        p.LossPercent.Should().BeLessThan(100);

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        var s = await NetTools.DownloadSpeedAsync(http, 10_000_000);
        output.WriteLine($"download {s.Mbps:0.0} Mbps ({s.Bytes} bytes in {s.Elapsed.TotalSeconds:0.0} s)");
        s.Bytes.Should().Be(10_000_000);
        s.Mbps.Should().BeGreaterThan(0);
    }
}

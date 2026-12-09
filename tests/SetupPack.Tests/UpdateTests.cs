using FluentAssertions;
using Xunit.Abstractions;
using SetupPack.Installer;

namespace SetupPack.Tests;

public class UpdateTests(ITestOutputHelper output)
{
    private const string Json = """
        {"tag_name":"v2.74.0","body":"notes","html_url":"https://github.com/X1NPAR1/SetupPack/releases/tag/v2.74.0","draft":false,"prerelease":false,
         "assets":[{"name":"SetupPack-Setup-2.74.0.exe","browser_download_url":"https://x/setup.exe","size":100},
                   {"name":"SetupPack-Setup-2.74.0.exe.sha256","browser_download_url":"https://x/setup.exe.sha256","size":64}]}
        """;

    [Fact]
    public void Parses_release_with_setup_and_checksum()
    {
        var u = UpdateService.Parse(Json)!;
        u.Version.Should().Be(new Version(2, 74, 0));
        u.SetupName.Should().Be("SetupPack-Setup-2.74.0.exe");
        u.ShaUrl.Should().EndWith(".sha256");
    }

    [Fact]
    public void Release_without_checksum_is_ignored()
    {
        UpdateService.Parse(Json.Replace("SetupPack-Setup-2.74.0.exe.sha256", "other.txt", StringComparison.Ordinal)).Should().BeNull();
        UpdateService.Parse(Json.Replace("\"prerelease\":false", "\"prerelease\":true", StringComparison.Ordinal)).Should().BeNull();
    }

    [Theory]
    [InlineData("ABCDEF0123456789abcdef0123456789ABCDEF0123456789abcdef0123456789")]
    [InlineData("abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789  SetupPack-Setup.exe\n")]
    [InlineData("abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789 *SetupPack-Setup.exe")]
    public void Parses_sha_file_formats(string text) =>
        UpdateService.ParseSha(text).Should().Be("abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789");

    [Fact]
    public void Rejects_bad_sha_file() => ((Action)(() => UpdateService.ParseSha("not-a-hash"))).Should().Throw<InvalidOperationException>();

    [Fact]
    public async Task Sha256_of_file()
    {
        var f = Path.GetTempFileName();
        await File.WriteAllTextAsync(f, "abc");
        (await UpdateService.Sha256Async(f)).Should().Be("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
        File.Delete(f);
    }

    /// <summary>End to end against the real GitHub release: an older app sees the update and the download verifies.</summary>
    [Fact]
    [Trait("Category", "RealMachine")]
    public async Task Real_update_downloads_and_verifies_sha256()
    {
        using var http = new HttpClient();
        var svc = new UpdateService(http);
        var u = await svc.CheckAsync(new Version(2, 73, 2));
        u.Should().NotBeNull("the latest release must carry setup + .sha256");
        output.WriteLine($"offered {u!.Tag}: {u.SetupName} ({u.SetupSize / 1048576.0:0.0} MB)");
        var path = await svc.DownloadAsync(u, null);
        output.WriteLine($"verified {path}");
        File.Exists(path).Should().BeTrue();
        File.Delete(path);
    }

    [Fact]
    [Trait("Category", "RealMachine")]
    public async Task Real_github_check_does_not_offer_older_version()
    {
        using var http = new HttpClient();
        var u = await new UpdateService(http).CheckAsync(new Version(99, 0, 0));
        u.Should().BeNull();
        var any = await new UpdateService(http).CheckAsync(new Version(0, 0, 1));
        output.WriteLine(any is null ? "latest release has no .sha256 yet" : $"latest: {any.Tag} {any.SetupName}");
    }
}

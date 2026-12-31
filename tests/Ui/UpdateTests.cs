using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using WhoDidThat.Ui;
using Xunit;

/// <summary>The updater against a made-up GitHub, without the internet.</summary>
public class UpdateTests
{
    static readonly byte[] Setup = Encoding.ASCII.GetBytes("new installer");
    static readonly string Good = Convert.ToHexString(SHA256.HashData(Setup)).ToLower();

    class Fake(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) => Task.FromResult(answer(r));
    }
    static Updates With(string tag, string digest, string name = "WhoDidThat-Setup.exe") => new(new HttpClient(new Fake(r =>
        r.RequestUri.Host == "api.test"
            ? new(HttpStatusCode.OK) { Content = new StringContent($$"""[{"draft":true,"prerelease":false,"tag_name":"v999.0.0","assets":[]},{"draft":false,"prerelease":true,"tag_name":"{{tag}}","html_url":"https://x.test/page","assets":[{"name":"{{name}}","browser_download_url":"https://x.test/setup"{{(digest == null ? "" : $",\"digest\":\"{digest}\"")}}}]}]""") }
            : new(HttpStatusCode.OK) { Content = new ByteArrayContent(Setup) })), "https://api.test");

    [Theory]
    [InlineData("v99.0.0", true)] [InlineData("99.1", true)] [InlineData("v0.0.1", false)] [InlineData("beta", false)]
    public async Task Offers_only_newer_versions(string tag, bool offered) => Assert.Equal(offered, await With(tag, "sha256:" + Good).Newer() != null);

    [Fact] public async Task Same_version_is_not_offered() => Assert.Null(await With("v" + Updates.Mine, "sha256:" + Good).Newer());
    [Fact] public async Task No_checksum_or_other_file_is_not_offered() { Assert.Null(await With("v99.0.0", null).Newer()); Assert.Null(await With("v99.0.0", "sha256:" + Good, "other.exe").Newer()); }
    [Fact] public async Task No_release_yet_is_fine() => Assert.Null(await new Updates(new(new Fake(_ => new(HttpStatusCode.NotFound))), "https://api.test").Newer());

    [Fact] public async Task Intact_file_is_kept_and_locked_and_a_changed_one_is_deleted()
    {
        var dir = Directory.CreateTempSubdirectory("wdt-").FullName; var file = Path.Combine(dir, "WhoDidThat-Setup.exe");
        try
        {
            var u = With("v99.0.0", "sha256:" + Good); double last = 0;
            using (await u.Download(await u.Newer(), dir, p => last = p)) { Assert.Equal(1, last); Assert.Equal(Setup, File.ReadAllBytes(file)); Assert.Throws<IOException>(() => File.WriteAllText(file, "swapped")); }
            var bad = With("v99.0.0", "sha256:" + new string('0', 64));
            await Assert.ThrowsAsync<InvalidDataException>(async () => await bad.Download(await bad.Newer(), dir, _ => { })); Assert.False(File.Exists(file));
        }
        finally { Directory.Delete(dir, true); }
    }
}

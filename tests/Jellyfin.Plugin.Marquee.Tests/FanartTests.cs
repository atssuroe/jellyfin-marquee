using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Jellyfin.Plugin.Marquee.Services;
using Xunit;

namespace Jellyfin.Plugin.Marquee.Tests;

public class FanartTests
{
    private const string Series = """
        {
          "name": "Example",
          "thetvdb_id": "12345",
          "tvposter": [
            { "id": "1", "url": "https://assets.fanart.tv/fanart/tv/12345/tvposter/a.jpg", "lang": "ja", "likes": "9" },
            { "id": "2", "url": "http://assets.fanart.tv/fanart/tv/12345/tvposter/b.jpg", "lang": "en", "likes": "2" },
            { "id": "3", "url": "https://assets.fanart.tv/fanart/tv/12345/tvposter/c.jpg", "lang": "en", "likes": "5" },
            { "id": "4", "url": "https://evil.example.com/x.jpg", "lang": "en", "likes": "99" }
          ],
          "seasonposter": [
            { "id": "5", "url": "https://assets.fanart.tv/fanart/tv/12345/seasonposter/s1.jpg", "lang": "en", "likes": "1", "season": "1" },
            { "id": "6", "url": "https://assets.fanart.tv/fanart/tv/12345/seasonposter/s2.jpg", "lang": "en", "likes": "7", "season": "2" }
          ],
          "hdtvlogo": [
            { "id": "7", "url": "https://assets.fanart.tv/fanart/tv/12345/hdtvlogo/l.png", "lang": "00", "likes": "3" }
          ]
        }
        """;

    private static FanartSet Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return FanartClient.Parse(doc.RootElement);
    }

    [Fact]
    public void PicksThePreferredLanguageThenTheMostLiked()
    {
        var set = Parse(Series);
        Assert.Equal("https://assets.fanart.tv/fanart/tv/12345/tvposter/a.jpg", set.Pick(["tvposter"], "ja"));
        Assert.Equal("https://assets.fanart.tv/fanart/tv/12345/tvposter/c.jpg", set.Pick(["tvposter"], "de"));
    }

    [Fact]
    public void IgnoresImagesOffFanartTvAndUpgradesToHttps()
    {
        var set = Parse(Series);
        Assert.DoesNotContain(set.Lists["tvposter"], i => i.Url.Contains("evil", System.StringComparison.Ordinal));
        Assert.Contains(set.Lists["tvposter"], i => i.Url == "https://assets.fanart.tv/fanart/tv/12345/tvposter/b.jpg");
    }

    [Fact]
    public void SeasonPostersMatchTheSeason()
    {
        var set = Parse(Series);
        Assert.Equal("https://assets.fanart.tv/fanart/tv/12345/seasonposter/s1.jpg", set.Pick(["seasonposter"], "en", 1));
        Assert.Null(set.Pick(["seasonposter"], "en", 3));
    }

    [Fact]
    public void FallsThroughToTheNextListAndTreats00AsTextFree()
    {
        var set = Parse(Series);
        Assert.Equal("https://assets.fanart.tv/fanart/tv/12345/hdtvlogo/l.png", set.Pick(["clearlogo", "hdtvlogo"], "en"));
        Assert.Equal(string.Empty, set.Lists["hdtvlogo"][0].Lang);
        Assert.Null(set.Pick(["hdclearart"], "en"));
    }

    [Fact]
    public void TokensAreStableAndOpaque()
    {
        var a = FanartClient.Token("https://assets.fanart.tv/x.jpg");
        Assert.Equal(a, FanartClient.Token("https://assets.fanart.tv/x.jpg"));
        Assert.NotEqual(a, FanartClient.Token("https://assets.fanart.tv/y.jpg"));
        Assert.Equal(32, a.Length);
    }

    [Theory]
    [InlineData("https://assets.fanart.tv/a.jpg", true)]
    [InlineData("http://fanart.tv/a.jpg", true)]
    [InlineData("https://fanart.tv.evil.com/a.jpg", false)]
    [InlineData("file:///etc/passwd", false)]
    [InlineData("", false)]
    public void OnlyFanartHosts(string url, bool ok) => Assert.Equal(ok, FanartClient.IsFanartUrl(url));

    [Fact]
    public async Task FetchesInTheBackgroundThenServesTheDownloadedImage()
    {
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3 };
        var unique = Guid.NewGuid().ToString("N");
        var json = Series.Replace("hdtvlogo/l.png", "hdtvlogo/" + unique + ".png", StringComparison.Ordinal);
        string? apiUrl = null;
        var handler = new Handler(request =>
        {
            var url = request.RequestUri!.ToString();
            if (url.StartsWith("https://webservice.fanart.tv/", StringComparison.Ordinal))
            {
                apiUrl = url;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(png) };
        });
        var client = new FanartClient(new Factory(handler), NullLogger<FanartClient>.Instance);
        var arrived = new TaskCompletionSource();
        client.ArtworkArrived += (_, _) => arrived.TrySetResult();

        Assert.False(client.TryGet(FanartClient.SeriesPath("12345"), "project", "personal", out _));
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("https://webservice.fanart.tv/v3.2/tv/12345?api_key=project&client_key=personal", apiUrl);

        Assert.True(client.TryGet(FanartClient.SeriesPath("12345"), "project", "personal", out var set));
        var logo = set!.Pick(["hdtvlogo"], "en")!;
        var pageUrl = client.ImageUrl(logo);
        Assert.StartsWith("api/fanart/", pageUrl, StringComparison.Ordinal);

        var image = await client.GetImageAsync(pageUrl["api/fanart/".Length..]);
        Assert.NotNull(image);
        Assert.Equal("image/png", image!.Value.MimeType);
        Assert.Equal(png, await File.ReadAllBytesAsync(image.Value.Path));
        File.Delete(image.Value.Path);

        Assert.Null(await client.GetImageAsync(FanartClient.Token("https://assets.fanart.tv/never-handed-out.png")));
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}

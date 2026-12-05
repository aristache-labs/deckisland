using System.Net;
using System.Text.Json.Nodes;
using AgentSpeed.Core.Network;
using AgentSpeed.Core.Pricing;

namespace AgentSpeed.Core.Tests;

public sealed class PriceCatalogSyncTests
{
    [Fact]
    public async Task ValidUpdateIsRestoredAndMalformedDownloadKeepsIt()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "prices.json");
            var book = new PriceBook();
            var valid = JsonNode.Parse(book.Current.Data)!;
            int version = book.CurrentVersion + 1;
            valid["version"] = version;
            valid["updated"] = DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            using var handler = new Stub(valid.ToJsonString());
            using var http = new HttpClient(handler);
            var sync = new PriceCatalogSync(path, book);

            Assert.True(await sync.CheckAsync(false, CancellationToken.None, http));
            Assert.Equal(version, book.CurrentVersion);
            Assert.False(await sync.CheckAsync(false, CancellationToken.None, http));
            Assert.Equal(1, handler.Requests);

            handler.Body = "{}";
            Assert.False(await sync.CheckAsync(true, CancellationToken.None, http));
            Assert.NotNull(sync.Error);
            var restored = new PriceBook();
            new PriceCatalogSync(path, restored).Load();
            Assert.Equal(version, restored.CurrentVersion);
        }
        finally { folder.Delete(recursive: true); }
    }

    private sealed class Stub(string body) : HttpMessageHandler
    {
        public string Body = body;
        public int Requests;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Body) });
        }
    }
}

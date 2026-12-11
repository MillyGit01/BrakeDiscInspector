using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using BrakeDiscInspector_GUI_ROI.Workflow;

namespace BrakeDiscInspector_GUI_ROI.Tests;

public class BatchInferenceClientTests
{
    private static readonly BackendClient.BatchInferInput[] Inputs =
    {
        new("inspection-1", new byte[] { 10 }, "one.png", """{"kind":"annulus"}"""),
        new("inspection-2", new byte[] { 20 }, "two.png", """{"kind":"circle"}""")
    };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PairsImagesAndShapesAndRejectsSwappedResults(bool correctOrder)
    {
        using var http = new HttpClient(new BatchHandler(correctOrder));
        var client = new BackendClient(http) { RecipeId = "knu_sc1_v2" };
        var task = client.InferBatchAsync("DefaultRole", 0.2, Inputs, CancellationToken.None);
        if (!correctOrder)
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => task);
            return;
        }
        var results = await task;
        Assert.Equal(0.7, results[0].score);
        Assert.Equal("ng", results[0].decision);
        Assert.Equal(0.4, results[1].score);
        Assert.Equal("ok", results[1].decision);
    }

    private sealed class BatchHandler(bool correctOrder) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("/infer_batch", request.RequestUri!.AbsolutePath);
            Assert.Equal("knu_sc1_v2", request.Headers.GetValues("X-Recipe-Id").Single());
            var form = Assert.IsType<MultipartFormDataContent>(request.Content);
            static string Name(HttpContent part) => part.Headers.ContentDisposition!.Name!.Trim('"');
            var images = form.Where(part => Name(part) == "images").ToArray();
            Assert.Equal(2, images.Length);
            Assert.Equal(Inputs[0].Bytes, await images[0].ReadAsByteArrayAsync(ct));
            Assert.Equal(Inputs[1].Bytes, await images[1].ReadAsByteArrayAsync(ct));
            Assert.Equal("Inspection", await form.Single(part => Name(part) == "role_id").ReadAsStringAsync(ct));
            Assert.Equal("true", await form.Single(part => Name(part) == "include_heatmap").ReadAsStringAsync(ct));
            using var items = JsonDocument.Parse(await form.Single(part => Name(part) == "items").ReadAsStringAsync(ct));
            Assert.Equal("inspection-1", items.RootElement[0].GetProperty("model_key").GetString());
            Assert.Equal("annulus", items.RootElement[0].GetProperty("shape").GetProperty("kind").GetString());
            Assert.Equal("circle", items.RootElement[1].GetProperty("shape").GetProperty("kind").GetString());
            var first = """{"roi_id":"inspection-1","score":0.7,"decision":"ng"}""";
            var second = """{"roi_id":"inspection-2","score":0.4,"decision":"ok"}""";
            string results = correctOrder ? first + "," + second : second + "," + first;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"results\":[" + results + "]}", Encoding.UTF8, "application/json")
            };
        }
    }
}

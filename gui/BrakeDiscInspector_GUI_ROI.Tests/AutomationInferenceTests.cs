using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using BrakeDiscInspector_GUI_ROI.Models;
using BrakeDiscInspector_GUI_ROI.Workflow;

namespace BrakeDiscInspector_GUI_ROI.Tests;

public class AutomationInferenceTests
{
    [Theory]
    [InlineData(2, 1)]
    [InlineData(3, 3)]
    [InlineData(4, 4)]
    public async Task GroupsEachFrameAndKeepsTheNgRegardlessOfItsPosition(int enabled, int ngIndex)
    {
        using var rig = new Inspection(enabled);
        rig.Backend.NgIndex = ngIndex;
        foreach (byte frame in new byte[] { 1, 2 })
        {
            rig.Frame = frame;
            rig.Backend.StateQueries.Clear();
            Assert.False(await rig.Workflow.EvaluateEnabledRoisForAutomationAsync(groupRois: true));
            Assert.Equal(Enumerable.Range(1, enabled).Select(i => $"inspection-{i}"), rig.Backend.StateQueries);
            for (int i = 0; i < enabled; i++)
            {
                var roi = rig.Rois[i];
                Assert.Equal(i + 1 != ngIndex, roi.LastResultOk);
                Assert.Equal(Score(i + 1), roi.LastScore);
                Assert.Equal(0.5, roi.CalibratedThreshold);
            }
            Assert.All(rig.Rois.Skip(enabled), roi => Assert.Null(roi.LastResultOk));
            Assert.NotNull(rig.DisplayedHeatmap);
            Assert.Equal(new byte[] { frame, (byte)ngIndex }, rig.DisplayedHeatmap!.Value.Crop);
            Assert.Equal(new byte[] { (byte)ngIndex }, rig.DisplayedHeatmap.Value.Heatmap);
        }

        Assert.Equal(2, rig.Backend.Calls.Count);
        for (byte frame = 1; frame <= 2; frame++)
        {
            var call = rig.Backend.Calls[frame - 1];
            Assert.Equal("/infer_batch", call.Path);
            Assert.Equal(Enumerable.Range(1, enabled).Select(i => $"inspection-{i}"), call.Ids);
            Assert.Equal(Enumerable.Range(1, enabled).Select(i => new byte[] { frame, (byte)i }), call.Images);
        }
        Assert.Equal(2 * enabled, rig.Exports.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UsesEachRoisOverrideAndReturnsTheSameGlobalDecision(bool grouped)
    {
        using var rig = new Inspection(2);
        rig.Backend.NgIndex = 1;
        rig.Rois[0].UseThresholdOverride = true;
        rig.Rois[0].ThresholdDefault = 0.9;
        Assert.True(await rig.Workflow.EvaluateEnabledRoisForAutomationAsync(groupRois: grouped));
        Assert.True(rig.Rois[0].LastResultOk);
        Assert.True(rig.Rois[1].LastResultOk);

        // The score exactly at the local threshold is NG even when the backend says OK.
        rig.Rois[1].UseThresholdOverride = true;
        rig.Rois[1].ThresholdDefault = Score(2);
        Assert.False(await rig.Workflow.EvaluateEnabledRoisForAutomationAsync(groupRois: grouped));
        Assert.True(rig.Rois[0].LastResultOk);
        Assert.False(rig.Rois[1].LastResultOk);
        Assert.Equal(grouped ? 2 : 4, rig.Backend.Calls.Count);
        Assert.All(rig.Backend.Calls, call => Assert.Equal(grouped ? "/infer_batch" : "/infer", call.Path));
    }

    [Fact]
    public async Task GroupFailureRetriesTheSameExportsAndContinuesPastTheFirstNg()
    {
        using var rig = new Inspection(4);
        rig.Rois[1].Enabled = false;
        rig.Backend.FailGroups = true;
        rig.Backend.NgIndex = 1;
        rig.Backend.StateQueries.Clear();

        Assert.False(await rig.Workflow.EvaluateEnabledRoisForAutomationAsync(groupRois: true));
        Assert.Equal(new[] { "inspection-1", "inspection-3", "inspection-4" }, rig.Backend.StateQueries);
        Assert.Equal(new[] { 1, 3, 4 }, rig.Exports);
        Assert.Equal(new[] { "/infer_batch", "/infer", "/infer", "/infer" }, rig.Backend.Calls.Select(c => c.Path));
        var group = rig.Backend.Calls[0];
        var singles = rig.Backend.Calls.Skip(1).ToArray();
        Assert.Equal(new[] { "inspection-1", "inspection-3", "inspection-4" }, group.Ids);
        for (int i = 0; i < singles.Length; i++)
        {
            Assert.Equal(group.Ids[i], Assert.Single(singles[i].Ids));
            Assert.Equal(group.Images[i], Assert.Single(singles[i].Images));
        }
        Assert.Equal(new bool?[] { false, null, true, true }, rig.Rois.Select(r => r.LastResultOk));
    }

    [Fact]
    public async Task OneEnabledRoiUsesIndividualEndpointEvenWhenGroupingIsRequested()
    {
        using var rig = new Inspection(3);
        rig.Rois[0].Enabled = rig.Rois[1].Enabled = false;
        rig.Backend.StateQueries.Clear();
        Assert.True(await rig.Workflow.EvaluateEnabledRoisForAutomationAsync(groupRois: true));
        Assert.Equal("inspection-3", Assert.Single(rig.Backend.StateQueries));
        var call = Assert.Single(rig.Backend.Calls);
        Assert.Equal("/infer", call.Path);
        Assert.Equal("inspection-3", Assert.Single(call.Ids));
        Assert.Equal(new byte[] { 1, 3 }, Assert.Single(call.Images));
        Assert.Equal(3, Assert.Single(rig.Exports));
    }

    [Fact]
    public async Task CancelledInspectionSendsNoRequestsAndExportsNothing()
    {
        using var rig = new Inspection(4);
        var before = rig.Backend.RequestCount;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            rig.Workflow.EvaluateEnabledRoisForAutomationAsync(new CancellationToken(true), groupRois: true));
        Assert.Empty(rig.Exports);
        Assert.Equal(before, rig.Backend.RequestCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AbortsIfTheSourceChangesBeforePublishingDecisions(bool reusedPath)
    {
        using var rig = new Inspection(2);
        if (reusedPath)
            rig.CaptureVersion = index => (byte)index;
        else
            rig.Backend.BeforeGroupResponse = () => rig.Frame = 2;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            rig.Workflow.EvaluateEnabledRoisForAutomationAsync(groupRois: true));
        Assert.All(rig.Rois, roi => Assert.Null(roi.LastResultOk));
        Assert.Equal(reusedPath ? 0 : 1, rig.Backend.Calls.Count);
    }

    [Fact]
    public async Task SupersededSelectionDiscardsResultsEvenWhenThePathIsSelectedAgain()
    {
        using var rig = new Inspection(2);
        using var selection = new CancellationTokenSource();
        rig.Backend.BeforeGroupResponse = selection.Cancel;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            rig.Workflow.EvaluateEnabledRoisForAutomationAsync(selection.Token, groupRois: true));
        Assert.All(rig.Rois, roi => Assert.Null(roi.LastResultOk));
        rig.Backend.BeforeGroupResponse = null;
        Assert.True(await rig.Workflow.EvaluateEnabledRoisForAutomationAsync(groupRois: true));
        Assert.All(rig.Rois.Take(2), roi => Assert.True(roi.LastResultOk));
    }

    [Fact]
    public void SelectingAnInspectionTabManuallyStillRequestsItsState()
    {
        using var rig = new Inspection(2);
        rig.Backend.StateQueries.Clear();
        rig.Workflow.OnInspectionTabChanged(2);
        Assert.Equal("inspection-2", Assert.Single(rig.Backend.StateQueries));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SelectionOverlapsStatusWithAlignmentAndWaitsForBothBeforeInference(bool matches)
    {
        using var rig = new Inspection(2);
        rig.Backend.StateQueries.Clear();
        var alignment = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var status = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Backend.StatusGate = status.Task;
        var inspection = rig.Workflow.EvaluateSelectedImageAsync(() => alignment.Task, CancellationToken.None);
        Assert.Equal(new[] { "inspection-1", "inspection-2" }, rig.Backend.StateQueries);
        Assert.Empty(rig.Exports);
        alignment.SetResult(matches);
        Assert.Empty(rig.Backend.Calls);
        if (matches) status.SetResult();
        await inspection.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(matches ? 1 : 0, rig.Backend.Calls.Count);
        Assert.Equal(matches ? 2 : 0, rig.Exports.Count);
        Assert.Equal(2, rig.Backend.StateQueries.Count);
    }

    [Fact]
    public async Task SelectionPublishesBothRoiVerdictsAndGlobalBadgeBeforeDrawingTheFirstHeatmap()
    {
        using var rig = new Inspection(2);
        rig.Backend.NgIndex = 1;
        var painting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.DrawHeatmap = () => { painting.TrySetResult(); return release.Task; };
        var inspection = rig.Workflow.EvaluateSelectedImageAsync(() => Task.FromResult(true), CancellationToken.None);
        try
        {
            await painting.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.False(inspection.IsCompleted);
            Assert.False(rig.Rois[0].LastResultOk);
            Assert.True(rig.Rois[1].LastResultOk);
            Assert.False(rig.GlobalBadge);
            Assert.Equal("/infer_batch", Assert.Single(rig.Backend.Calls).Path);
        }
        finally { release.TrySetResult(); }
        await inspection;
    }

    [Fact]
    public async Task SelectionDiscardsTheGroupedResponseWhenAnotherImageWasSelected()
    {
        using var rig = new Inspection(2);
        using var selection = new CancellationTokenSource();
        rig.Backend.BeforeGroupResponse = selection.Cancel;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            rig.Workflow.EvaluateSelectedImageAsync(() => Task.FromResult(true), selection.Token));
        Assert.All(rig.Rois, roi => Assert.Null(roi.LastResultOk));
        Assert.Null(rig.GlobalBadge);
    }

    [Fact]
    public async Task SelectionSkipsInferenceIfTheRecipeChangesWhileAligning()
    {
        using var rig = new Inspection(2);
        await rig.Workflow.EvaluateSelectedImageAsync(() =>
        {
            rig.Workflow.SetLayoutName("OtherRecipe");
            return Task.FromResult(true);
        }, CancellationToken.None);
        Assert.Empty(rig.Exports);
        Assert.Empty(rig.Backend.Calls);
        Assert.All(rig.Rois, roi => Assert.Null(roi.LastResultOk));
    }

    [Fact]
    public async Task SelectionRetriesIndividuallyWithTheSameCropsAndOneStatusPerRoi()
    {
        using var rig = new Inspection(2);
        rig.Backend.StateQueries.Clear();
        rig.Backend.FailGroups = true;
        rig.Backend.NgIndex = 2;
        await rig.Workflow.EvaluateSelectedImageAsync(() => Task.FromResult(true), CancellationToken.None);
        Assert.Equal(new[] { "inspection-1", "inspection-2" }, rig.Backend.StateQueries);
        Assert.Equal(new[] { 1, 2 }, rig.Exports);
        Assert.Equal(new[] { "/infer_batch", "/infer", "/infer" }, rig.Backend.Calls.Select(call => call.Path));
        Assert.True(rig.Rois[0].LastResultOk);
        Assert.False(rig.Rois[1].LastResultOk);
        Assert.False(rig.GlobalBadge);
    }

    [Fact]
    public async Task SelectionExportsOnlyEnabledSlotsTogetherBeforeAnyCanvasActivation()
    {
        using var rig = new Inspection(4, useDirectCrops: true);
        rig.Rois[1].Enabled = rig.Rois[3].Enabled = false;
        rig.Backend.NgIndex = 3;
        rig.Backend.StateQueries.Clear();
        rig.Activations.Clear(); // Ignore the initial tab selected when the recipe is loaded.
        rig.Backend.BeforeGroupResponse = () => Assert.Empty(rig.Activations);
        await rig.Workflow.EvaluateSelectedImageAsync(() => Task.FromResult(true), CancellationToken.None);
        Assert.Equal(new[] { 1, 3 }, Assert.Single(rig.DirectGroups));
        Assert.Empty(rig.Exports);
        var call = Assert.Single(rig.Backend.Calls);
        Assert.Equal(new[] { "inspection-1", "inspection-3" }, call.Ids);
        Assert.Equal(new[] { new byte[] { 1, 1 }, new byte[] { 1, 3 } }, call.Images);
        Assert.Equal(new[] { "inspection-1", "inspection-3" }, rig.Backend.StateQueries);
        Assert.Equal(new bool?[] { true, null, false, null }, rig.Rois.Select(roi => roi.LastResultOk));
        Assert.Equal(new byte[] { 1, 3 }, rig.DisplayedHeatmap!.Value.Crop);
    }

    [Fact]
    public async Task GroupedAutomationRejectsAnUpdatedFrameWithTheSameFilename()
    {
        using var rig = new Inspection(2, useDirectCrops: true);
        rig.Backend.BeforeGroupResponse = () => rig.FrameIdentity = new object();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            rig.Workflow.EvaluateEnabledRoisForAutomationAsync(groupRois: true));
        Assert.Single(rig.DirectGroups);
        Assert.Single(rig.Backend.Calls);
        Assert.All(rig.Rois, roi => Assert.Null(roi.LastResultOk));
    }

    private static double Score(int index) => 0.1 * index;

    private sealed class Inspection : IDisposable
    {
        public readonly RecordingHandler Backend = new();
        public readonly List<int> Exports = new();
        public readonly ObservableCollection<InspectionRoiConfig> Rois;
        public readonly WorkflowViewModel Workflow;
        private readonly HttpClient _http;
        private readonly string[] _frames = { Path.GetTempFileName(), Path.GetTempFileName() };
        public byte Frame = 1;
        public Func<int, byte>? CaptureVersion;
        public (byte[] Crop, byte[] Heatmap)? DisplayedHeatmap;
        public Func<Task>? DrawHeatmap;
        public bool? GlobalBadge;

        public List<int[]> DirectGroups { get; } = new();
        public List<int> Activations { get; } = new();
        public object FrameIdentity { get; set; } = new();

        public Inspection(int enabled, bool useDirectCrops = false)
        {
            Rois = new(Enumerable.Range(1, 4).Select(i => new InspectionRoiConfig(i) { Enabled = i <= enabled }));
            _http = new HttpClient(Backend);
            Workflow = new WorkflowViewModel(new BackendClient(_http), new DatasetManager("AutomationInferenceTests"),
                Export, () => _frames[Frame - 1], _ => { }, (roi, heatmap, _) =>
                {
                    DisplayedHeatmap = (roi.PngBytes, heatmap);
                    return DrawHeatmap?.Invoke() ?? Task.CompletedTask;
                }, () => DisplayedHeatmap = null, value => GlobalBadge = value, Activate,
                exportInspectionSlotsAsync: useDirectCrops ? ExportSlots : null, getFrameIdentity: () => FrameIdentity);
            Workflow.SetLayoutName("AutomationInferenceTests");
            Workflow.SetInspectionRoisCollection(Rois);
        }

        private void Activate(int index)
        {
            Activations.Add(index);
            Workflow.OnInspectionTabChanged(index);
        }

        private Task<RoiExportResult[]> ExportSlots(IReadOnlyList<int> indices, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            DirectGroups.Add(indices.ToArray());
            return Task.FromResult(indices.Select(BuildCrop).ToArray());
        }

        private Task<RoiExportResult?> Export()
        {
            var index = Workflow.SelectedInspectionRoi!.Index;
            Exports.Add(index);
            return Task.FromResult<RoiExportResult?>(BuildCrop(index));
        }

        private RoiExportResult BuildCrop(int index)
        {
            var version = CaptureVersion?.Invoke(index) ?? Frame;
            return new RoiExportResult(new byte[] { version, (byte)index }, """{"kind":"rectangle"}""",
                new RoiModel { Id = $"inspection-{index}" }, $"frame-{version}", $"crop-{version}-{index}", new Int32Rect(0, 0, 1, 1));
        }

        public void Dispose()
        {
            _http.Dispose();
            foreach (var path in _frames) File.Delete(path);
        }
    }

    private record Call(string Path, string[] Ids, byte[][] Images);

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public readonly List<Call> Calls = new();
        public readonly ConcurrentQueue<string> StateQueries = new();
        public int RequestCount;
        public int NgIndex;
        public bool FailGroups;
        public Action? BeforeGroupResponse;
        public Task? StatusGate;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref RequestCount);
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/state")
            {
                var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
                StateQueries.Enqueue(query["roi_id"]!);
                if (StatusGate != null) await StatusGate.WaitAsync(ct);
                return Json(new { status = "ok", memory_fitted = true, calib_present = true });
            }
            if (path is not ("/infer_batch" or "/infer")) return new HttpResponseMessage(HttpStatusCode.NotFound);

            var form = (MultipartFormDataContent)request.Content!;
            IEnumerable<HttpContent> Parts(string name) =>
                form.Where(p => p.Headers.ContentDisposition!.Name!.Trim('"') == name);
            string[] ids;
            if (path == "/infer_batch")
            {
                using var items = JsonDocument.Parse(await Parts("items").Single().ReadAsStringAsync(ct));
                ids = items.RootElement.EnumerateArray().Select(i => i.GetProperty("roi_id").GetString()!).ToArray();
            }
            else ids = new[] { await Parts("roi_id").Single().ReadAsStringAsync(ct) };

            var images = await Task.WhenAll(Parts(path == "/infer_batch" ? "images" : "image")
                .Select(p => p.ReadAsByteArrayAsync(ct)));
            Calls.Add(new Call(path, ids, images));
            if (path == "/infer_batch" && FailGroups) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            if (path == "/infer_batch") BeforeGroupResponse?.Invoke();
            var results = ids.Select(id =>
            {
                var index = int.Parse(id.Split('-')[1]);
                return new { roi_id = id, score = Score(index), threshold = 0.5, decision = NgIndex == index ? "ng" : "ok",
                    heatmap_png_base64 = Convert.ToBase64String(new[] { (byte)index }) };
            }).ToArray();
            return path == "/infer_batch" ? Json(new { results }) : Json(results.Single());
        }

        private static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json")
        };
    }
}

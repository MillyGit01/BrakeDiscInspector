using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using BrakeDiscInspector_GUI_ROI.Models;
using BrakeDiscInspector_GUI_ROI.Util;
using OpenCvSharp;

namespace BrakeDiscInspector_GUI_ROI.Workflow
{
    public sealed partial class WorkflowViewModel
    {
        private sealed record MasterMatchKey(Mat Pattern1, Mat? Pattern2, Rect Search1, Rect Search2,
            string Feature1, string Feature2, int Threshold1, int Threshold2, int RotRange, double ScaleMin, double ScaleMax);

        private sealed record MasterMatchTrace(LocalMatcher.LocalMatchResult Result, List<string> Log);
        private sealed record PreparedMasterMatches(MasterMatchKey Key, MasterMatchTrace First, MasterMatchTrace? Second);

        private sealed class MasterInput : IDisposable
        {
            private readonly RoiModel _patternRoi, _searchRoi;
            private readonly Mat _pattern;
            private readonly LocalMatcher.TemplateVariantSet? _variants;

            public MasterInput(RoiModel patternRoi, RoiModel searchRoi, Mat pattern, LocalMatcher.TemplateVariantSet? variants)
            {
                _patternRoi = patternRoi.Clone();
                _searchRoi = searchRoi.Clone();
                _pattern = pattern.SubMat(0, pattern.Rows, 0, pattern.Cols);
                try { _variants = variants?.Retain(_pattern); }
                catch { _pattern.Dispose(); throw; }
            }

            public MasterMatchTrace Match(Mat image, string role, string feature, int threshold, MasterMatchKey key)
            {
                var log = new List<string>();
                var result = LocalMatcher.MatchInSearchROIWithDetailsGray(image, _patternRoi, _searchRoi, feature,
                    threshold, key.RotRange, key.ScaleMin, key.ScaleMax, _pattern, log.Add, role, _variants);
                return new MasterMatchTrace(result, log);
            }

            public void Dispose()
            {
                _variants?.Dispose();
                _pattern.Dispose();
            }
        }

        internal async Task<LocalMatcher.LocalMatchResult?> MatchSingleAsync(Mat gray, MasterLayout layout,
            AnalyzeOptions options, CancellationToken ct)
        {
            if (!layout.SingleMaster || MasterRequirements.Missing(layout).Length != 0) return null;
            MasterInput first;
            MasterMatchKey key;
            lock (_masterPatternCacheLock)
            {
                var pattern = GetOrLoadPatternCached(layout.Master1PatternImagePath, "M1");
                if (pattern == null) return null;
                key = new MasterMatchKey(pattern, null, LocalMatcher.RectFromRoi(gray, layout.Master1Search), default,
                    options.FeatureM1, "", options.ThrM1 > 0 ? options.ThrM1 : AnchorScoreMin, 0,
                    options.RotRange, options.ScaleMin, options.ScaleMax);
                first = new MasterInput(layout.Master1Pattern, layout.Master1Search, pattern,
                    GetOrBuildPatternVariants(pattern, key.RotRange, key.ScaleMin, key.ScaleMax, "M1"));
            }
            using (first)
            {
                var trace = await Task.Run(() => first.Match(gray, "M1", key.Feature1, key.Threshold1, key), ct);
                foreach (var message in trace.Log) PatternLog(message);
                return trace.Result;
            }
        }

        private async Task PrepareBatchMatchesAsync(BatchImageContext ctx, CancellationToken ct)
        {
            var timer = Stopwatch.StartNew();
            ctx.Matches = await ComputeBatchMatchesAsync(ctx.Gray, ct).ConfigureAwait(false);
            GuiLog.Info($"[batch-prefetch] file='{Path.GetFileName(ctx.Path)}' masters_ms={timer.ElapsedMilliseconds} prepared={ctx.Matches != null}");
        }

        private async Task<PreparedMasterMatches?> ComputeBatchMatchesAsync(Mat image, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            MasterInput? first = null, second = null;
            MasterMatchKey? key = null;
            try
            {
                InvokeOnUi(() =>
                {
                    var layout = _layoutOriginal;
                    if (layout == null || MasterRequirements.Missing(layout, checkFiles: false).Length != 0) return;
                    var a = layout.Analyze ?? new AnalyzeOptions();
                    lock (_masterPatternCacheLock)
                    {
                        var p1 = GetOrLoadPatternCached(layout.Master1PatternImagePath, "M1");
                        var p2 = layout.SingleMaster ? null : GetOrLoadPatternCached(layout.Master2PatternImagePath, "M2");
                        if (p1 == null || (!layout.SingleMaster && p2 == null)) return;
                        key = new MasterMatchKey(p1, p2, LocalMatcher.RectFromRoi(image, layout.Master1Search),
                            layout.SingleMaster ? default : LocalMatcher.RectFromRoi(image, layout.Master2Search), GetBatchFeatureM1(), GetBatchFeatureM2(),
                            GetBatchThrM1(), GetBatchThrM2(), a.RotRange, a.ScaleMin, a.ScaleMax);
                        first = new MasterInput(layout.Master1Pattern, layout.Master1Search, p1,
                            GetOrBuildPatternVariants(p1, a.RotRange, a.ScaleMin, a.ScaleMax, "M1"));
                        if (!layout.SingleMaster)
                            second = new MasterInput(layout.Master2Pattern, layout.Master2Search, p2,
                                GetOrBuildPatternVariants(p2, a.RotRange, a.ScaleMin, a.ScaleMax, "M2"));
                    }
                });
                if (key == null || first == null) return null;
                if (second == null)
                {
                    var match = await Task.Run(() => first.Match(image, "M1", key.Feature1, key.Threshold1, key), ct).ConfigureAwait(false);
                    return new PreparedMasterMatches(key, match, null);
                }
                var results = await Task.WhenAll(
                    Task.Run(() => first.Match(image, "M1", key.Feature1, key.Threshold1, key), ct),
                    Task.Run(() => second.Match(image, "M2", key.Feature2, key.Threshold2, key), ct)).ConfigureAwait(false);
                return new PreparedMasterMatches(key, results[0], results[1]);
            }
            finally
            {
                first?.Dispose();
                second?.Dispose();
            }
        }
    }
}

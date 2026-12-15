using System.IO;
using System.Net.Http;
using System.Text.Json;
using BrakeDiscInspector_GUI_ROI.Workflow;
using OpenCvSharp;
using Xunit;

namespace BrakeDiscInspector_GUI_ROI.Tests;

public class SingleMasterTests
{
    [Theory]
    [InlineData("Soporte_14")]
    [InlineData("Soporte_14.json")]
    [InlineData("Soporte_14.layout")]
    [InlineData("Soporte_14.layout.json")]
    [InlineData("Soporte_14.layout.LAYOUT.json")]
    public void SuffixIsAppliedOnce(string file)
    {
        var path = Path.Combine("Layouts", file);
        var canonical = MasterLayoutManager.EnsureLayoutJsonExtension(path);
        Assert.Equal(Path.Combine("Layouts", "Soporte_14.layout.json"), canonical);
        Assert.Equal("Soporte_14", MasterLayoutManager.GetLayoutNameFromPath(path));
        Assert.Equal(canonical, MasterLayoutManager.EnsureLayoutJsonExtension(canonical));
    }

    [Fact]
    public void MigrationPreservesSourceAndNeverOverwritesAnExistingTarget()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var name = Guid.NewGuid().ToString("N");
            var path = Path.Combine(dir.FullName, name + ".layout.layout.json");
            var original = "{\"RecipeNumber\":42,\"unknown\":\"preserved\"}";
            File.WriteAllText(path, original);
            var fixedPath = LayoutFiles.ResolveForLoad(path);
            Assert.Equal(original, File.ReadAllText(path));
            using var json = JsonDocument.Parse(File.ReadAllText(fixedPath));
            Assert.Equal("preserved", json.RootElement.GetProperty("unknown").GetString());
            File.WriteAllText(fixedPath, "independent");
            Assert.Throws<IOException>(() => LayoutFiles.ResolveForLoad(path));
            Assert.Equal("independent", File.ReadAllText(fixedPath));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void IncompleteLayoutsStayEditableAndRequireExplicitSingleMasterMode()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(dir.FullName, "recipe.layout.json");
            File.WriteAllText(path, """{"Master1Pattern":{"Width":20,"Height":12},"Master2Pattern":{},"Master2Search":{},"Inspection2":{"Width":0},"SamplesFolder":""}""");
            var layout = MasterLayoutManager.LoadFromFile(path);
            Assert.False(layout.SingleMaster);
            Assert.Null(layout.Master2Pattern);
            Assert.Null(layout.Master2Search);
            Assert.Null(layout.Inspection2);
            Assert.Contains("búsqueda M1", MasterRequirements.Missing(layout, false));
            layout.Master1Search = new RoiModel { Width = 60, Height = 50, Role = RoiRole.Master1Search };
            Assert.Contains("patrón M2", MasterRequirements.Missing(layout, false));
            layout.SingleMaster = true;
            Assert.Empty(MasterRequirements.Missing(layout, false));
            Assert.Contains("PNG", MasterRequirements.Missing(layout));
            MasterLayoutManager.SaveAs(new Preset { Home = dir.FullName }, layout.DeepClone(), path);
            var saved = MasterLayoutManager.LoadFromFile(path);
            Assert.True(saved.SingleMaster);
            Assert.Equal(60, saved.Master1Search!.Width);
            Assert.Null(saved.Master2Pattern);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void TranslationPreservesGeometryEvenWhenAStoredRoiUsedAnotherAnchor()
    {
        var input = RoiPlacementInput.Translation(new ImgPoint(30, 40), new ImgPoint(42, 33), "image");
        var roi = new RoiModel { Shape = RoiShape.Annulus, CX = 90, CY = 60, R = 15, RInner = 7, AngleDeg = -23 };
        var placed = RoiPlacementEngine.Place(input, Array.Empty<RoiModel>(), new[] { roi });
        var result = Assert.Single(placed.InspectionsPlaced);
        Assert.Equal((102d, 53d), result.GetCenter());
        Assert.Equal(-23, result.AngleDeg);
        Assert.Equal(15, result.R);
        Assert.Equal(7, result.RInner);
        Assert.Equal((90d, 60d), roi.GetCenter());
    }

    [StaFact]
    public async Task SingleMasterBatchRejectsMissingPatternAndNeverFallsBackFromTwoToOne()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(dir.FullName, "frame.png");
            var template = Path.Combine(dir.FullName, "template.png");
            using var image = new Mat(150, 150, MatType.CV_8UC1, Scalar.Black);
            Cv2.Rectangle(image, new Rect(50, 40, 35, 38), Scalar.White, -1);
            Cv2.Circle(image, new Point(68, 55), 7, Scalar.Black, -1);
            using (var crop = new Mat(image, new Rect(45, 35, 48, 48))) Cv2.ImWrite(template, crop);
            Cv2.ImWrite(file, image);
            using var http = new HttpClient();
            var vm = new WorkflowViewModel(new BackendClient(http), new DatasetManager("SingleTest"),
                () => Task.FromResult<RoiExportResult?>(null), () => file, _ => { },
                (_, _, _) => Task.CompletedTask, () => { }, _ => { }, _ => { });
            var layout = new MasterLayout
            {
                SingleMaster = true,
                Master1PatternImagePath = template,
                Master1Pattern = new RoiModel { Role = RoiRole.Master1Pattern, X = 60, Y = 50, Width = 48, Height = 48 },
                Master1Search = new RoiModel { Role = RoiRole.Master1Search, X = 75, Y = 75, Width = 140, Height = 140 },
                Inspection1 = new RoiModel { Id = "Inspection_1", X = 80, Y = 90, Width = 20, Height = 15 },
                Analyze = new AnalyzeOptions { FeatureM1 = "tm_rot", ThrM1 = 90, UseLocalMatcher = true, RotRange = 0, ScaleMin = 1, ScaleMax = 1 }
            };
            vm.SetMasterLayout(layout);
            vm.SetInspectionRoisCollection(layout.InspectionRois);
            await vm.RepositionInspectionRoisAsync(file);
            Assert.InRange(vm.Inspection1!.X, 88.5, 89.5);
            Assert.InRange(vm.Inspection1.Y, 98.5, 99.5);
            await vm.RepositionInspectionRoisAsync(file);
            Assert.InRange(vm.Inspection1.X, 88.5, 89.5);
            layout.SingleMaster = false;
            vm.SetMasterLayout(layout);
            await vm.RepositionInspectionRoisAsync(file);
            Assert.Equal(80, vm.Inspection1!.X);
            layout.SingleMaster = true;
            vm.SetMasterLayout(layout);
            image.SetTo(Scalar.Black);
            Cv2.ImWrite(file, image);
            await vm.RepositionInspectionRoisAsync(file);
            Assert.Equal(80, vm.Inspection1!.X);
        }
        finally { dir.Delete(true); }
    }
}

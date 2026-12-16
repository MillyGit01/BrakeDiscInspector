using System.Text.Json;
using BrakeDiscInspector_GUI_ROI;
using BrakeDiscInspector_GUI_ROI.Helpers;
using Xunit;

namespace BrakeDiscInspector_GUI_ROI.Tests;

public class MasterLayoutTests
{
    [Fact]
    public void RapidMasterSaveRetries_PreserveEveryPreviousPattern()
    {
        var folder = Directory.CreateTempSubdirectory("bdi-master-");
        try
        {
            var pattern = Path.Combine(folder.FullName, "master1_pattern.png");
            var versions = new[] { "a", "b", "c", "d", "e" };
            foreach (var version in versions)
            {
                File.WriteAllText(pattern, version);
                ObsoleteFileHelper.MoveExistingFilesToObsolete(folder.FullName, "master1_pattern*.png");
            }

            var archive = RecipePathHelper.GetObsoleteFolder(folder.FullName);
            var saved = Directory.GetFiles(archive, "master1_pattern*.png").Select(File.ReadAllText);
            Assert.Equal(versions, saved.OrderBy(value => value));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void AnnulusRoiSerialization_RoundTripsInnerRadius()
    {
        var layout = new MasterLayout
        {
            Inspection = new RoiModel
            {
                Shape = RoiShape.Annulus,
                CX = 150,
                CY = 120,
                R = 60,
                RInner = 25,
                AngleDeg = 12.5
            }
        };

        if (layout.Inspection is not null)
        {
            layout.Inspection.Width = layout.Inspection.R * 2.0;
            layout.Inspection.Height = layout.Inspection.Width;
        }

        string json = JsonSerializer.Serialize(layout);
        var roundTrip = JsonSerializer.Deserialize<MasterLayout>(json);

        Assert.NotNull(roundTrip);
        Assert.NotNull(roundTrip!.Inspection);
        Assert.Equal(RoiShape.Annulus, roundTrip.Inspection!.Shape);
        Assert.Equal(25, roundTrip.Inspection.RInner);
        Assert.Equal(60, roundTrip.Inspection.R);
    }

    [Fact]
    public void AnalyzeDisableRot_DefaultsToFalse_WhenMissing()
    {
        const string json = "{\"Analyze\":{\"ScaleLock\":true}}";

        var layout = JsonSerializer.Deserialize<MasterLayout>(json);

        Assert.NotNull(layout);
        Assert.False(layout!.Analyze.DisableRot);
    }

    [Fact]
    public void LoadFromFile_NormalizesRecipeLightingAndCameraDefaults()
    {
        var dir = Path.Combine(Path.GetTempPath(), "bdi-layout-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "legacy.layout.json");

        try
        {
            File.WriteAllText(path, "{\"RecipeNumber\":0,\"LightingNumber\":0,\"Cameras\":[]}");

            var layout = MasterLayoutManager.LoadFromFile(path);

            Assert.Equal(1, layout.RecipeNumber);
            Assert.Equal(1, layout.LightingNumber);
            Assert.Single(layout.Cameras);
            Assert.Equal(1, layout.Cameras[0].Index);
            Assert.Equal("Camera 1", layout.Cameras[0].Alias);
            Assert.Equal("Disabled", layout.Cameras[0].Provider);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }
}

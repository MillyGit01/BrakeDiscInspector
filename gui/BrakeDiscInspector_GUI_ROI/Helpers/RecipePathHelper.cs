using System;
using System.IO;
using System.Linq;

namespace BrakeDiscInspector_GUI_ROI.Helpers
{
    public static class RecipePathHelper
    {
        public static string RecipesRoot => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Recipes");

        public static string GetLayoutFolder(string layoutName)
            => Path.Combine(RecipesRoot, Sanitize(layoutName));

        public static string GetDatasetFolder(string layoutName)
            => Path.Combine(GetLayoutFolder(layoutName), "Dataset");

        public static string GetModelFolder(string layoutName)
            => Path.Combine(GetLayoutFolder(layoutName), "Model");

        public static string GetMasterFolder(string layoutName)
            => Path.Combine(GetLayoutFolder(layoutName), "Master");

        public static string GetCamerasFolder(string layoutName)
            => Path.Combine(GetLayoutFolder(layoutName), "Cameras");

        public static string GetCameraCaptureFolder(string layoutName, string? serialNumber, string? alias)
        {
            var serial = Sanitize(string.IsNullOrWhiteSpace(serialNumber) ? "serial_pending" : serialNumber);
            var cameraAlias = Sanitize(string.IsNullOrWhiteSpace(alias) ? "Camera" : alias);
            return Path.Combine(GetCamerasFolder(layoutName), $"{serial}_{cameraAlias}");
        }

        public static string GetObsoleteFolder(string baseFolder)
            => Path.Combine(baseFolder, "obsolete");

        public static void EnsureRecipeFolders(string layoutName)
        {
            Directory.CreateDirectory(GetLayoutFolder(layoutName));
            Directory.CreateDirectory(GetMasterFolder(layoutName));
            Directory.CreateDirectory(GetCamerasFolder(layoutName));
            PruneEmptyLegacyFolders(layoutName);
        }

        public static void PruneEmptyLegacyFolders(string layoutName)
        {
            DeleteIfEmpty(GetModelFolder(layoutName));

            var datasetFolder = GetDatasetFolder(layoutName);
            if (Directory.Exists(datasetFolder))
            {
                foreach (var dir in Directory.GetDirectories(datasetFolder, "*", SearchOption.AllDirectories)
                             .OrderByDescending(d => d.Length))
                {
                    DeleteIfEmpty(dir);
                }

                DeleteIfEmpty(datasetFolder);
            }
        }

        private static void DeleteIfEmpty(string path)
        {
            try
            {
                if (Directory.Exists(path)
                    && !Directory.EnumerateFileSystemEntries(path).Any())
                {
                    Directory.Delete(path);
                }
            }
            catch
            {
                // Best-effort cleanup only. Existing data must never block app startup.
            }
        }

        private static string Sanitize(string? layoutName)
        {
            if (string.IsNullOrWhiteSpace(layoutName))
            {
                return "DefaultLayout";
            }

            foreach (var c in Path.GetInvalidFileNameChars())
            {
                layoutName = layoutName.Replace(c, '_');
            }

            return layoutName;
        }
    }

    public static class ObsoleteFileHelper
    {
        public static void MoveExistingFilesToObsolete(string baseFolder, string searchPattern = "*.*")
        {
            if (!Directory.Exists(baseFolder))
            {
                return;
            }

            var obsoleteFolder = RecipePathHelper.GetObsoleteFolder(baseFolder);
            Directory.CreateDirectory(obsoleteFolder);

            foreach (var file in Directory.GetFiles(baseFolder, searchPattern))
            {
                var fileName = Path.GetFileName(file);
                var target = Path.Combine(obsoleteFolder, fileName);

                if (File.Exists(target))
                {
                    var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                    var stem = Path.GetFileNameWithoutExtension(fileName) + "_" + stamp;
                    var extension = Path.GetExtension(fileName);
                    target = Path.Combine(obsoleteFolder, stem + extension);
                    // El operador puede reintentar el guardado dentro del mismo segundo.
                    for (int i = 1; File.Exists(target); i++)
                        target = Path.Combine(obsoleteFolder, $"{stem}_{i}{extension}");
                }
                File.Move(file, target, overwrite: false);
            }
        }
    }
}

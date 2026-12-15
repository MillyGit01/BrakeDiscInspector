using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using BrakeDiscInspector_GUI_ROI.Helpers;

namespace BrakeDiscInspector_GUI_ROI;

internal static class LayoutFiles
{
    private const string Suffix = ".layout.json";

    public static string Name(string path)
    {
        var name = Path.GetFileName(path);
        if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            name = name[..^5];
        while (name.EndsWith(".layout", StringComparison.OrdinalIgnoreCase))
            name = name[..^7];
        return name;
    }

    public static string CanonicalPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return path;
        return Path.Combine(Path.GetDirectoryName(path) ?? "", Name(path) + Suffix);
    }

    public static void ValidateRecipeName(string name)
    {
        if (!Regex.IsMatch(name, @"\A[A-Za-z0-9][A-Za-z0-9_-]{0,63}\z") ||
            name.Equals("last", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Usa de 1 a 64 letras sin acentos, números, guiones o guiones bajos. Empieza por una letra o un número. «last» está reservado.");
    }

    // Migrate only repeated layout suffixes. Never mix two existing recipes.
    public static string ResolveForLoad(string path)
    {
        var target = CanonicalPath(path);
        if (string.Equals(path, target, StringComparison.OrdinalIgnoreCase)) return path;
        var name = Name(path);
        ValidateRecipeName(name);
        if (File.Exists(target))
            throw new IOException($"Ya existe {Path.GetFileName(target)}. Abre esa receta. La copia con extensión duplicada se conserva aparte.");

        var oldName = Path.GetFileName(path)[..^Suffix.Length];
        var oldRoot = RecipePathHelper.GetLayoutFolder(oldName);
        var newRoot = RecipePathHelper.GetLayoutFolder(name);
        var doc = JsonNode.Parse(File.ReadAllText(path))?.AsObject() ?? throw new InvalidDataException("Receta vacía.");
        if (Directory.Exists(oldRoot))
        {
            if (Directory.Exists(newRoot))
                throw new IOException($"Ya hay archivos en {newRoot}. Se cancela la recuperación para no mezclarlos.");
            var temp = newRoot + ".recuperacion-" + Guid.NewGuid().ToString("N");
            CopyTree(oldRoot, temp);
            Directory.Move(temp, newRoot);
            foreach (var key in new[] { "Master1PatternImagePath", "Master2PatternImagePath" })
            {
                if (doc[key]?.GetValue<string>() is not { Length: > 0 } source) continue;
                var copy = Path.Combine(newRoot, "Master", Path.GetFileName(source));
                if (File.Exists(copy)) doc[key] = copy;
            }
        }
        var tmp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(tmp, doc.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, target);
        return target;
    }

    private static void CopyTree(string source, string destination)
    {
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("No se pueden copiar enlaces de carpetas de receta.");
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        foreach (var dir in Directory.EnumerateDirectories(source))
            CopyTree(dir, Path.Combine(destination, Path.GetFileName(dir)));
    }
}

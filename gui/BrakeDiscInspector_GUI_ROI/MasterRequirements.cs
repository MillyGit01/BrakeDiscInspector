using System;
using System.Collections.Generic;
using System.IO;
using BrakeDiscInspector_GUI_ROI.Models;

namespace BrakeDiscInspector_GUI_ROI;

internal static class MasterRequirements
{
    internal static bool Valid(RoiModel? r) => r != null && r.Shape switch
    {
        RoiShape.Rectangle => double.IsFinite(r.X) && double.IsFinite(r.Y) &&
            double.IsFinite(r.Width) && double.IsFinite(r.Height) && r.Width > 0 && r.Height > 0,
        RoiShape.Circle or RoiShape.Annulus => double.IsFinite(r.CX) && double.IsFinite(r.CY) &&
            double.IsFinite(r.R) && r.R > 0 && (r.Shape != RoiShape.Annulus || r.RInner >= 0 && r.RInner < r.R),
        _ => false
    };

    internal static void RemoveEmptyRegions(MasterLayout layout)
    {
        if (!Valid(layout.Master1Pattern)) layout.Master1Pattern = null;
        if (!Valid(layout.Master1Search)) layout.Master1Search = null;
        if (!Valid(layout.Master2Pattern)) layout.Master2Pattern = null;
        if (!Valid(layout.Master2Search)) layout.Master2Search = null;
        if (!Valid(layout.Inspection1)) layout.Inspection1 = null;
        if (!Valid(layout.Inspection2)) layout.Inspection2 = null;
        if (!Valid(layout.Inspection3)) layout.Inspection3 = null;
        if (!Valid(layout.Inspection4)) layout.Inspection4 = null;
    }

    internal static string Missing(MasterLayout layout, bool checkFiles = true)
    {
        var problems = new List<string>();
        void Check(string id, RoiModel? pattern, RoiModel? search, string? path)
        {
            if (!Valid(pattern)) problems.Add("patrón " + id);
            else if (checkFiles && !File.Exists(path)) problems.Add("archivo PNG de " + id);
            if (!Valid(search)) problems.Add("zona de búsqueda " + id);
            else if (Valid(pattern))
            {
                static (double W, double H) Size(RoiModel roi) => roi.Shape == RoiShape.Rectangle
                    ? (roi.Width, roi.Height) : (2 * roi.R, 2 * roi.R);
                var p = Size(pattern!);
                var s = Size(search!);
                if (s.W < p.W || s.H < p.H) problems.Add("ampliar la búsqueda de " + id);
            }
        }
        Check("M1", layout.Master1Pattern, layout.Master1Search, layout.Master1PatternImagePath);
        if (!layout.SingleMaster)
            Check("M2", layout.Master2Pattern, layout.Master2Search, layout.Master2PatternImagePath);
        return string.Join(", ", problems);
    }
}

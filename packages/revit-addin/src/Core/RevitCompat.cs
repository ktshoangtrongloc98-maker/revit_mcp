using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Newtonsoft.Json.Linq;

namespace RevitMCP.Addin.Core
{
    /// <summary>
    /// Cross-version compatibility utilities for Autodesk Revit 2022-2026
    /// (ElementId int/long migration in 2024+, millimeter unit conversions,
    /// parameter helpers, category resolution, and ViewRange inspection).
    /// </summary>
    public static class RevitCompat
    {
        public static long GetIdValue(this ElementId? id)
        {
            if (id == null) return -1L;
#if REVIT2024_OR_GREATER
            return id.Value;
#else
            return id.IntegerValue;
#endif
        }

        public static ElementId ToElementId(long id)
        {
#if REVIT2024_OR_GREATER
            return new ElementId(id);
#else
            return new ElementId(checked((int)id));
#endif
        }

        public static bool IsValidId(ElementId? id) => id != null && id != ElementId.InvalidElementId && id.GetIdValue() >= 0;

        // --- Unit conversions (Internal Revit unit = decimal feet) ---

        public static double MmToFeet(double mm) =>
            UnitUtils.ConvertToInternalUnits(mm, UnitTypeId.Millimeters);

        public static double FeetToMm(double feet) =>
            Math.Round(UnitUtils.ConvertFromInternalUnits(feet, UnitTypeId.Millimeters), 3);

        public static double SqFeetToSqMeters(double sqFeet) =>
            Math.Round(UnitUtils.ConvertFromInternalUnits(sqFeet, UnitTypeId.SquareMeters), 4);

        public static double CuFeetToCuMeters(double cuFeet) =>
            Math.Round(UnitUtils.ConvertFromInternalUnits(cuFeet, UnitTypeId.CubicMeters), 4);

        public static double DegreesToRadians(double degrees) => degrees * Math.PI / 180.0;

        public static double RadiansToDegrees(double radians) => Math.Round(radians * 180.0 / Math.PI, 4);

        public static double ParseLengthMm(JToken? token, double defaultMm = 0.0)
        {
            if (token == null || token.Type == JTokenType.Null) return defaultMm;
            return token.Value<double>();
        }

        public static XYZ ParsePointMm(JToken? token, double defaultZMm = 0.0)
        {
            if (token == null || token.Type != JTokenType.Object)
                throw new ArgumentException("Expected point object { x, y, z? } in millimeters.");

            double x = token["x"]?.Value<double>() ?? throw new ArgumentException("Point missing 'x' (mm).");
            double y = token["y"]?.Value<double>() ?? throw new ArgumentException("Point missing 'y' (mm).");
            double z = token["z"]?.Value<double>() ?? defaultZMm;

            return new XYZ(MmToFeet(x), MmToFeet(y), MmToFeet(z));
        }

        public static object SerializePointMm(XYZ pt) => new
        {
            x = FeetToMm(pt.X),
            y = FeetToMm(pt.Y),
            z = FeetToMm(pt.Z)
        };

        public static object? SerializeBoundingBoxMm(BoundingBoxXYZ? bb)
        {
            if (bb == null) return null;
            return new
            {
                min = SerializePointMm(bb.Min),
                max = SerializePointMm(bb.Max)
            };
        }

        // --- Category resolution ---

        private static readonly Dictionary<string, BuiltInCategory> CategoryAliases =
            new Dictionary<string, BuiltInCategory>(StringComparer.OrdinalIgnoreCase)
            {
                ["Walls"] = BuiltInCategory.OST_Walls,
                ["Wall"] = BuiltInCategory.OST_Walls,
                ["Floors"] = BuiltInCategory.OST_Floors,
                ["Floor"] = BuiltInCategory.OST_Floors,
                ["Ceilings"] = BuiltInCategory.OST_Ceilings,
                ["Roofs"] = BuiltInCategory.OST_Roofs,
                ["Doors"] = BuiltInCategory.OST_Doors,
                ["Door"] = BuiltInCategory.OST_Doors,
                ["Windows"] = BuiltInCategory.OST_Windows,
                ["Window"] = BuiltInCategory.OST_Windows,
                ["Columns"] = BuiltInCategory.OST_Columns,
                ["StructuralColumns"] = BuiltInCategory.OST_StructuralColumns,
                ["Structural Columns"] = BuiltInCategory.OST_StructuralColumns,
                ["Beams"] = BuiltInCategory.OST_StructuralFraming,
                ["StructuralFraming"] = BuiltInCategory.OST_StructuralFraming,
                ["Structural Framing"] = BuiltInCategory.OST_StructuralFraming,
                ["StructuralFoundations"] = BuiltInCategory.OST_StructuralFoundation,
                ["Rooms"] = BuiltInCategory.OST_Rooms,
                ["Room"] = BuiltInCategory.OST_Rooms,
                ["Levels"] = BuiltInCategory.OST_Levels,
                ["Grids"] = BuiltInCategory.OST_Grids,
                ["Views"] = BuiltInCategory.OST_Views,
                ["Sheets"] = BuiltInCategory.OST_Sheets,
                ["Furniture"] = BuiltInCategory.OST_Furniture,
                ["GenericModels"] = BuiltInCategory.OST_GenericModel,
                ["Generic Models"] = BuiltInCategory.OST_GenericModel,
                ["Stairs"] = BuiltInCategory.OST_Stairs,
                ["Ramps"] = BuiltInCategory.OST_Ramps,
                ["Railings"] = BuiltInCategory.OST_StairsRailing,
                ["Lines"] = BuiltInCategory.OST_Lines,
                ["DetailLines"] = BuiltInCategory.OST_Lines,
                ["TextNotes"] = BuiltInCategory.OST_TextNotes,
                ["Dimensions"] = BuiltInCategory.OST_Dimensions,
                ["PlumbingFixtures"] = BuiltInCategory.OST_PlumbingFixtures,
                ["LightingFixtures"] = BuiltInCategory.OST_LightingFixtures,
                ["MechanicalEquipment"] = BuiltInCategory.OST_MechanicalEquipment,
                ["ElectricalEquipment"] = BuiltInCategory.OST_ElectricalEquipment,
                ["Ducts"] = BuiltInCategory.OST_DuctCurves,
                ["Pipes"] = BuiltInCategory.OST_PipeCurves,
                ["TitleBlocks"] = BuiltInCategory.OST_TitleBlocks,
            };

        public static bool TryResolveBuiltInCategory(Document doc, string? name, out BuiltInCategory result)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                result = BuiltInCategory.INVALID;
                return false;
            }

            string trimmed = name!.Trim();
            if (CategoryAliases.TryGetValue(trimmed, out result))
                return true;

            if (Enum.TryParse<BuiltInCategory>(trimmed, ignoreCase: true, out result) && result != BuiltInCategory.INVALID)
                return true;

            if (!trimmed.StartsWith("OST_", StringComparison.OrdinalIgnoreCase) &&
                Enum.TryParse<BuiltInCategory>("OST_" + trimmed.Replace(" ", ""), ignoreCase: true, out result) &&
                result != BuiltInCategory.INVALID)
                return true;

            // Match by localized/display category name in document
            foreach (Category cat in doc.Settings.Categories)
            {
                if (string.Equals(cat.Name, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    result = (BuiltInCategory)cat.Id.GetIdValue();
                    return true;
                }
            }

            result = BuiltInCategory.INVALID;
            return false;
        }

        // --- Level & FamilySymbol lookup helpers ---

        public static Level? FindLevel(Document doc, string? levelName, long? levelId = null)
        {
            if (levelId.HasValue)
            {
                return doc.GetElement(ToElementId(levelId.Value)) as Level;
            }

            var levels = new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(l => l.Elevation)
                .ToList();

            if (levels.Count == 0) return null;

            if (string.IsNullOrWhiteSpace(levelName))
            {
                // Prefer active view's GenLevel if available
                if (doc.ActiveView?.GenLevel != null) return doc.ActiveView.GenLevel;
                return levels.First();
            }

            return levels.FirstOrDefault(l => string.Equals(l.Name, levelName, StringComparison.OrdinalIgnoreCase))
                ?? levels.FirstOrDefault(l => l.Name.IndexOf(levelName, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public static FamilySymbol? FindFamilySymbol(
            Document doc,
            BuiltInCategory? category,
            string? familyName,
            string? typeName,
            long? typeId = null)
        {
            if (typeId.HasValue)
            {
                return doc.GetElement(ToElementId(typeId.Value)) as FamilySymbol;
            }

            var collector = new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol));
            if (category.HasValue && category.Value != BuiltInCategory.INVALID)
            {
                collector = collector.OfCategory(category.Value);
            }

            var symbols = collector.Cast<FamilySymbol>().ToList();
            if (symbols.Count == 0) return null;

            IEnumerable<FamilySymbol> query = symbols;
            if (!string.IsNullOrWhiteSpace(familyName))
            {
                var exactFam = query.Where(s => string.Equals(s.FamilyName, familyName, StringComparison.OrdinalIgnoreCase)).ToList();
                query = exactFam.Count > 0
                    ? exactFam
                    : query.Where(s => s.FamilyName.IndexOf(familyName, StringComparison.OrdinalIgnoreCase) >= 0);
            }

            if (!string.IsNullOrWhiteSpace(typeName))
            {
                var exactType = query.Where(s => string.Equals(s.Name, typeName, StringComparison.OrdinalIgnoreCase)).ToList();
                query = exactType.Count > 0
                    ? exactType
                    : query.Where(s => s.Name.IndexOf(typeName, StringComparison.OrdinalIgnoreCase) >= 0);
            }

            return query.FirstOrDefault();
        }

        // --- Parameter reading & writing ---

        public static object SerializeParameter(Parameter p)
        {
            object? rawValue = null;
            string? displayValue = p.AsValueString();

            switch (p.StorageType)
            {
                case StorageType.String:
                    rawValue = p.AsString();
                    break;
                case StorageType.Integer:
                    rawValue = p.AsInteger();
                    break;
                case StorageType.Double:
                    double d = p.AsDouble();
                    ForgeTypeId dataType = p.Definition.GetDataType();
                    if (dataType == SpecTypeId.Length)
                        rawValue = FeetToMm(d);
                    else if (dataType == SpecTypeId.Area)
                        rawValue = SqFeetToSqMeters(d);
                    else if (dataType == SpecTypeId.Volume)
                        rawValue = CuFeetToCuMeters(d);
                    else if (dataType == SpecTypeId.Angle)
                        rawValue = RadiansToDegrees(d);
                    else
                        rawValue = Math.Round(d, 6);
                    break;
                case StorageType.ElementId:
                    rawValue = p.AsElementId().GetIdValue();
                    break;
            }

            return new
            {
                name = p.Definition.Name,
                storageType = p.StorageType.ToString(),
                dataType = p.Definition.GetDataType()?.TypeId ?? "",
                isReadOnly = p.IsReadOnly,
                value = rawValue,
                displayValue = displayValue ?? rawValue?.ToString() ?? ""
            };
        }

        public static bool TrySetParameterValue(Parameter param, JToken valueToken, out string error)
        {
            error = string.Empty;
            if (param.IsReadOnly)
            {
                error = $"Parameter '{param.Definition.Name}' is read-only.";
                return false;
            }

            try
            {
                switch (param.StorageType)
                {
                    case StorageType.String:
                        param.Set(valueToken.Type == JTokenType.Null ? string.Empty : valueToken.ToString());
                        return true;

                    case StorageType.Integer:
                        if (valueToken.Type == JTokenType.Boolean)
                        {
                            param.Set(valueToken.Value<bool>() ? 1 : 0);
                        }
                        else if (int.TryParse(valueToken.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int intVal))
                        {
                            param.Set(intVal);
                        }
                        else if (bool.TryParse(valueToken.ToString(), out bool boolVal))
                        {
                            param.Set(boolVal ? 1 : 0);
                        }
                        else
                        {
                            error = $"Cannot convert '{valueToken}' to integer for parameter '{param.Definition.Name}'.";
                            return false;
                        }
                        return true;

                    case StorageType.Double:
                        if (valueToken.Type == JTokenType.String && !double.TryParse(valueToken.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                        {
                            if (param.SetValueString(valueToken.ToString()))
                                return true;
                            error = $"Cannot parse value string '{valueToken}' for parameter '{param.Definition.Name}'.";
                            return false;
                        }

                        double num = valueToken.Value<double>();
                        ForgeTypeId dataType = param.Definition.GetDataType();
                        if (dataType == SpecTypeId.Length)
                            num = MmToFeet(num);
                        else if (dataType == SpecTypeId.Angle)
                            num = DegreesToRadians(num);
                        else if (dataType == SpecTypeId.Area)
                            num = UnitUtils.ConvertToInternalUnits(num, UnitTypeId.SquareMeters);
                        else if (dataType == SpecTypeId.Volume)
                            num = UnitUtils.ConvertToInternalUnits(num, UnitTypeId.CubicMeters);

                        param.Set(num);
                        return true;

                    case StorageType.ElementId:
                        long idVal = valueToken.Value<long>();
                        param.Set(ToElementId(idVal));
                        return true;

                    default:
                        error = $"Unsupported storage type '{param.StorageType}' for parameter '{param.Definition.Name}'.";
                        return false;
                }
            }
            catch (Exception ex)
            {
                error = $"Failed setting parameter '{param.Definition.Name}': {ex.Message}";
                return false;
            }
        }

        // --- ViewRange helper (vital for Plan Views & HTL TOOL 2D annotation workflows) ---

        public static object? SerializeViewRange(View view)
        {
            if (view is not ViewPlan viewPlan) return null;
            try
            {
                PlanViewRange range = viewPlan.GetViewRange();
                return new
                {
                    topClipOffsetMm = FeetToMm(range.GetOffset(PlanViewPlane.TopClipPlane)),
                    cutPlaneOffsetMm = FeetToMm(range.GetOffset(PlanViewPlane.CutPlane)),
                    bottomClipOffsetMm = FeetToMm(range.GetOffset(PlanViewPlane.BottomClipPlane)),
                    viewDepthOffsetMm = FeetToMm(range.GetOffset(PlanViewPlane.ViewDepthPlane)),
                    topClipLevelId = range.GetLevelId(PlanViewPlane.TopClipPlane).GetIdValue(),
                    cutPlaneLevelId = range.GetLevelId(PlanViewPlane.CutPlane).GetIdValue(),
                    bottomClipLevelId = range.GetLevelId(PlanViewPlane.BottomClipPlane).GetIdValue(),
                    viewDepthLevelId = range.GetLevelId(PlanViewPlane.ViewDepthPlane).GetIdValue()
                };
            }
            catch
            {
                return null;
            }
        }
    }
}

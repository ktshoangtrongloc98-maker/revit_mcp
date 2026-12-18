using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMCP.Addin.Bridge;
using RevitMCP.Addin.Core;

namespace RevitMCP.Addin.Commands
{
    /// <summary>
    /// Document inspection, element querying, family/type discovery, and UI selection commands.
    /// </summary>
    public static class DocumentQueryCommands
    {
        public static void Register(CommandRouter router)
        {
            router.Register("ping", Ping);
            router.Register("get_document_info", GetDocumentInfo);
            router.Register("list_levels", ListLevels);
            router.Register("list_grids", ListGrids);
            router.Register("list_categories", ListCategories);
            router.Register("list_family_types", ListFamilyTypes);
            router.Register("query_elements", QueryElements);
            router.Register("get_element_details", GetElementDetails);
            router.Register("get_selected_elements", GetSelectedElements);
            router.Register("select_elements", SelectElements);
        }

        private static object Ping(CommandContext ctx)
        {
            var app = ctx.UiApp.Application;
            Document? doc = ctx.Doc;

            return new
            {
                ok = true,
                bridge = "HTL TOOL - Revit MCP Bridge",
                bridgeVersion = "1.0.0",
                revitVersionName = app.VersionName,
                revitVersionNumber = app.VersionNumber,
                revitBuild = app.VersionBuild,
                activeDocument = doc != null ? new
                {
                    title = doc.Title,
                    pathName = doc.PathName,
                    isFamilyDocument = doc.IsFamilyDocument,
                    isWorkshared = doc.IsWorkshared,
                    activeView = doc.ActiveView != null ? new
                    {
                        id = doc.ActiveView.Id.GetIdValue(),
                        name = doc.ActiveView.Name,
                        viewType = doc.ActiveView.ViewType.ToString()
                    } : null
                } : null,
                security = new
                {
                    allowDynamicScripts = ctx.Settings.AllowDynamicScripts,
                    confirmDynamicScripts = ctx.Settings.ConfirmDynamicScripts,
                    confirmDestructiveActions = ctx.Settings.ConfirmDestructiveActions
                },
                units = "millimeters (mm) for lengths/coordinates, square meters (m2) for areas, degrees for angles"
            };
        }

        private static object GetDocumentInfo(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            ProjectInfo? pi = doc.ProjectInformation;
            View? activeView = doc.ActiveView;

            int levelCount = new FilteredElementCollector(doc).OfClass(typeof(Level)).GetElementCount();
            int gridCount = new FilteredElementCollector(doc).OfClass(typeof(Grid)).GetElementCount();
            int viewCount = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Count(v => !v.IsTemplate);
            int sheetCount = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).GetElementCount();
            int warningCount = doc.GetWarnings().Count;

            string lengthUnit = string.Empty;
            try
            {
                FormatOptions fo = doc.GetUnits().GetFormatOptions(SpecTypeId.Length);
                lengthUnit = fo.GetUnitTypeId()?.TypeId ?? string.Empty;
            }
            catch { }

            return new
            {
                title = doc.Title,
                pathName = doc.PathName,
                isFamilyDocument = doc.IsFamilyDocument,
                isWorkshared = doc.IsWorkshared,
                isModified = doc.IsModified,
                displayLengthUnit = lengthUnit,
                projectInfo = pi != null ? new
                {
                    name = pi.Name,
                    number = pi.Number,
                    clientName = pi.ClientName,
                    address = pi.Address,
                    buildingName = pi.BuildingName,
                    status = pi.Status,
                    issueDate = pi.IssueDate,
                    organizationName = pi.OrganizationName
                } : null,
                activeView = activeView != null ? new
                {
                    id = activeView.Id.GetIdValue(),
                    name = activeView.Name,
                    viewType = activeView.ViewType.ToString(),
                    scale = activeView.Scale,
                    levelName = activeView.GenLevel?.Name,
                    viewRange = RevitCompat.SerializeViewRange(activeView)
                } : null,
                counts = new
                {
                    levels = levelCount,
                    grids = gridCount,
                    views = viewCount,
                    sheets = sheetCount,
                    warnings = warningCount
                }
            };
        }

        private static object ListLevels(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            var levels = new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(l => l.Elevation)
                .Select(l => new
                {
                    id = l.Id.GetIdValue(),
                    name = l.Name,
                    elevationMm = RevitCompat.FeetToMm(l.Elevation),
                    projectElevationMm = RevitCompat.FeetToMm(l.ProjectElevation)
                })
                .ToList();

            return new { count = levels.Count, levels };
        }

        private static object ListGrids(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            var grids = new FilteredElementCollector(doc)
                .OfClass(typeof(Grid))
                .Cast<Grid>()
                .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g =>
                {
                    Curve c = g.Curve;
                    return new
                    {
                        id = g.Id.GetIdValue(),
                        name = g.Name,
                        isCurved = g.IsCurved,
                        lengthMm = RevitCompat.FeetToMm(c.Length),
                        start = RevitCompat.SerializePointMm(c.GetEndPoint(0)),
                        end = RevitCompat.SerializePointMm(c.GetEndPoint(1))
                    };
                })
                .ToList();

            return new { count = grids.Count, grids };
        }

        private static object ListCategories(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            bool includeEmpty = ctx.Params["includeEmpty"]?.Value<bool>() ?? false;

            var elements = new FilteredElementCollector(doc)
                .WhereElementIsNotElementType()
                .ToElements();

            var counts = new Dictionary<long, int>();
            foreach (Element el in elements)
            {
                if (el.Category == null) continue;
                long catId = el.Category.Id.GetIdValue();
                counts[catId] = counts.TryGetValue(catId, out int c) ? c + 1 : 1;
            }

            var categories = new List<object>();
            foreach (Category cat in doc.Settings.Categories)
            {
                long id = cat.Id.GetIdValue();
                int count = counts.TryGetValue(id, out int c) ? c : 0;
                if (!includeEmpty && count == 0) continue;

                BuiltInCategory bic = (BuiltInCategory)id;
                categories.Add(new
                {
                    id,
                    name = cat.Name,
                    builtInName = Enum.IsDefined(typeof(BuiltInCategory), bic) ? bic.ToString() : string.Empty,
                    categoryType = cat.CategoryType.ToString(),
                    instanceCount = count
                });
            }

            return new { count = categories.Count, categories };
        }

        private static object ListFamilyTypes(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            string? categoryFilter = ctx.Params["category"]?.Value<string>();
            string? search = ctx.Params["search"]?.Value<string>();
            int limit = Math.Max(1, Math.Min(ctx.Params["limit"]?.Value<int>() ?? 200, 1000));

            var collector = new FilteredElementCollector(doc).WhereElementIsElementType();

            if (!string.IsNullOrWhiteSpace(categoryFilter))
            {
                if (!RevitCompat.TryResolveBuiltInCategory(doc, categoryFilter, out BuiltInCategory bic))
                {
                    throw new RevitCommandException(
                        JsonRpcErrorCodes.InvalidParams,
                        $"Unknown category '{categoryFilter}'.");
                }
                collector = collector.OfCategory(bic);
            }

            var results = new List<object>();
            foreach (ElementType et in collector.OfType<ElementType>())
            {
                if (et.Category == null) continue;
                if (!string.IsNullOrWhiteSpace(search))
                {
                    bool match =
                        (et.FamilyName?.IndexOf(search, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0 ||
                        (et.Name?.IndexOf(search, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0;
                    if (!match) continue;
                }

                results.Add(new
                {
                    id = et.Id.GetIdValue(),
                    familyName = et.FamilyName,
                    typeName = et.Name,
                    category = et.Category.Name,
                    isFamilySymbol = et is FamilySymbol,
                    isActive = et is FamilySymbol fs ? fs.IsActive : (bool?)null
                });

                if (results.Count >= limit) break;
            }

            return new { count = results.Count, types = results };
        }

        private static object QueryElements(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            string? categoryFilter = ctx.Params["category"]?.Value<string>();
            string? familyName = ctx.Params["familyName"]?.Value<string>();
            string? typeName = ctx.Params["typeName"]?.Value<string>();
            string? levelName = ctx.Params["levelName"]?.Value<string>();
            long? viewId = ctx.Params["viewId"]?.Value<long?>();
            bool activeViewOnly = ctx.Params["activeViewOnly"]?.Value<bool>() ?? false;
            int limit = Math.Max(1, Math.Min(ctx.Params["limit"]?.Value<int>() ?? 100, 1000));

            JObject? paramFilter = ctx.Params["parameterFilter"] as JObject;
            string? paramName = paramFilter?["name"]?.Value<string>();
            string? paramOp = paramFilter?["operator"]?.Value<string>() ?? "equals";
            string? paramValue = paramFilter?["value"]?.ToString();

            FilteredElementCollector collector;
            if (viewId.HasValue)
            {
                collector = new FilteredElementCollector(doc, RevitCompat.ToElementId(viewId.Value));
            }
            else if (activeViewOnly && doc.ActiveView != null)
            {
                collector = new FilteredElementCollector(doc, doc.ActiveView.Id);
            }
            else
            {
                collector = new FilteredElementCollector(doc);
            }

            collector = collector.WhereElementIsNotElementType();

            if (!string.IsNullOrWhiteSpace(categoryFilter))
            {
                if (!RevitCompat.TryResolveBuiltInCategory(doc, categoryFilter, out BuiltInCategory bic))
                {
                    throw new RevitCommandException(
                        JsonRpcErrorCodes.InvalidParams,
                        $"Unknown category '{categoryFilter}'.");
                }
                collector = collector.OfCategory(bic);
            }

            var matched = new List<object>();
            int totalMatched = 0;

            foreach (Element el in collector)
            {
                if (el.Category == null) continue;

                ElementType? elType = doc.GetElement(el.GetTypeId()) as ElementType;
                string elFam = elType?.FamilyName ?? string.Empty;
                string elTypeName = elType?.Name ?? el.Name ?? string.Empty;

                if (!string.IsNullOrWhiteSpace(familyName) &&
                    elFam.IndexOf(familyName, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                if (!string.IsNullOrWhiteSpace(typeName) &&
                    elTypeName.IndexOf(typeName, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                string? elLevelName = ResolveElementLevelName(doc, el);
                if (!string.IsNullOrWhiteSpace(levelName) &&
                    (elLevelName == null || elLevelName.IndexOf(levelName, StringComparison.OrdinalIgnoreCase) < 0))
                    continue;

                if (!string.IsNullOrWhiteSpace(paramName) && !MatchesParameterFilter(el, elType, paramName, paramOp, paramValue))
                    continue;

                totalMatched++;
                if (matched.Count < limit)
                {
                    matched.Add(SummarizeElement(doc, el, elType, elLevelName));
                }
            }

            return new
            {
                totalMatched,
                returned = matched.Count,
                truncated = totalMatched > matched.Count,
                elements = matched
            };
        }

        private static object GetElementDetails(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            var ids = ExtractElementIds(ctx.Params);
            bool includeTypeParameters = ctx.Params["includeTypeParameters"]?.Value<bool>() ?? true;

            var details = new List<object>();
            var notFound = new List<long>();

            foreach (long idVal in ids)
            {
                Element? el = doc.GetElement(RevitCompat.ToElementId(idVal));
                if (el == null)
                {
                    notFound.Add(idVal);
                    continue;
                }

                ElementType? elType = doc.GetElement(el.GetTypeId()) as ElementType;
                var instanceParams = el.Parameters
                    .Cast<Parameter>()
                    .Where(p => p.Definition != null)
                    .OrderBy(p => p.Definition.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(RevitCompat.SerializeParameter)
                    .ToList();

                object? typeParams = null;
                if (includeTypeParameters && elType != null)
                {
                    typeParams = elType.Parameters
                        .Cast<Parameter>()
                        .Where(p => p.Definition != null)
                        .OrderBy(p => p.Definition.Name, StringComparer.OrdinalIgnoreCase)
                        .Select(RevitCompat.SerializeParameter)
                        .ToList();
                }

                details.Add(new
                {
                    id = el.Id.GetIdValue(),
                    uniqueId = el.UniqueId,
                    name = el.Name,
                    category = el.Category?.Name,
                    familyName = elType?.FamilyName,
                    typeName = elType?.Name,
                    typeId = elType?.Id.GetIdValue(),
                    levelName = ResolveElementLevelName(doc, el),
                    location = SerializeLocation(el.Location),
                    boundingBoxMm = RevitCompat.SerializeBoundingBoxMm(el.get_BoundingBox(null)),
                    parameters = instanceParams,
                    typeParameters = typeParams
                });
            }

            return new { count = details.Count, notFound, elements = details };
        }

        private static object GetSelectedElements(CommandContext ctx)
        {
            UIDocument uiDoc = ctx.RequireUiDocument();
            Document doc = uiDoc.Document;

            var selectedIds = uiDoc.Selection.GetElementIds();
            var items = new List<object>();
            foreach (ElementId id in selectedIds)
            {
                Element? el = doc.GetElement(id);
                if (el == null) continue;
                ElementType? elType = doc.GetElement(el.GetTypeId()) as ElementType;
                items.Add(SummarizeElement(doc, el, elType, ResolveElementLevelName(doc, el)));
            }

            return new { count = items.Count, elements = items };
        }

        private static object SelectElements(CommandContext ctx)
        {
            UIDocument uiDoc = ctx.RequireUiDocument();
            Document doc = uiDoc.Document;

            var rawIds = ExtractElementIds(ctx.Params);
            bool zoomToFit = ctx.Params["zoomToFit"]?.Value<bool>() ?? false;

            var validIds = new List<ElementId>();
            foreach (long idVal in rawIds)
            {
                ElementId eid = RevitCompat.ToElementId(idVal);
                if (doc.GetElement(eid) != null) validIds.Add(eid);
            }

            uiDoc.Selection.SetElementIds(validIds);
            if (zoomToFit && validIds.Count > 0)
            {
                uiDoc.ShowElements(validIds);
            }

            return new
            {
                selectedCount = validIds.Count,
                selectedIds = validIds.Select(id => id.GetIdValue()).ToList(),
                zoomedToFit = zoomToFit && validIds.Count > 0
            };
        }

        // --- Helpers ---

        internal static List<long> ExtractElementIds(JObject parameters)
        {
            var ids = new List<long>();
            if (parameters["elementIds"] is JArray arr)
            {
                foreach (JToken tok in arr) ids.Add(tok.Value<long>());
            }
            else if (parameters["elementId"] != null)
            {
                ids.Add(parameters["elementId"]!.Value<long>());
            }

            if (ids.Count == 0)
            {
                throw new RevitCommandException(
                    JsonRpcErrorCodes.InvalidParams,
                    "Specify 'elementId' or non-empty 'elementIds' array.");
            }
            return ids;
        }

        private static string? ResolveElementLevelName(Document doc, Element el)
        {
            if (RevitCompat.IsValidId(el.LevelId))
            {
                return (doc.GetElement(el.LevelId) as Level)?.Name;
            }

            Parameter? lvlParam = el.get_Parameter(BuiltInParameter.FAMILY_LEVEL_PARAM)
                ?? el.get_Parameter(BuiltInParameter.WALL_BASE_CONSTRAINT)
                ?? el.get_Parameter(BuiltInParameter.SCHEDULE_LEVEL_PARAM)
                ?? el.get_Parameter(BuiltInParameter.LEVEL_PARAM);

            if (lvlParam != null && lvlParam.StorageType == StorageType.ElementId)
            {
                return (doc.GetElement(lvlParam.AsElementId()) as Level)?.Name;
            }

            return null;
        }

        private static object SummarizeElement(Document doc, Element el, ElementType? elType, string? levelName)
        {
            return new
            {
                id = el.Id.GetIdValue(),
                name = el.Name,
                category = el.Category?.Name,
                familyName = elType?.FamilyName,
                typeName = elType?.Name,
                levelName,
                location = SerializeLocation(el.Location)
            };
        }

        private static object? SerializeLocation(Location? loc)
        {
            if (loc is LocationPoint lp)
            {
                return new
                {
                    kind = "point",
                    point = RevitCompat.SerializePointMm(lp.Point),
                    rotationDegrees = RevitCompat.RadiansToDegrees(lp.Rotation)
                };
            }
            if (loc is LocationCurve lc && lc.Curve != null)
            {
                return new
                {
                    kind = "curve",
                    curveType = lc.Curve.GetType().Name,
                    lengthMm = RevitCompat.FeetToMm(lc.Curve.Length),
                    start = RevitCompat.SerializePointMm(lc.Curve.GetEndPoint(0)),
                    end = RevitCompat.SerializePointMm(lc.Curve.GetEndPoint(1))
                };
            }
            return null;
        }

        private static bool MatchesParameterFilter(
            Element el,
            ElementType? elType,
            string? paramName,
            string op,
            string? expected)
        {
            if (string.IsNullOrWhiteSpace(paramName)) return true;
            Parameter? p = el.LookupParameter(paramName) ?? elType?.LookupParameter(paramName);
            if (p == null) return false;

            string actualStr = p.StorageType == StorageType.String
                ? (p.AsString() ?? string.Empty)
                : (p.AsValueString() ?? string.Empty);

            string exp = expected ?? string.Empty;
            switch (op.ToLowerInvariant())
            {
                case "contains":
                    return actualStr.IndexOf(exp, StringComparison.OrdinalIgnoreCase) >= 0;
                case "not_equals":
                    return !string.Equals(actualStr, exp, StringComparison.OrdinalIgnoreCase);
                case "gt":
                case "gte":
                case "lt":
                case "lte":
                    if (!double.TryParse(exp, out double expNum)) return false;
                    double actualNum = p.StorageType == StorageType.Double
                        ? (p.Definition.GetDataType() == SpecTypeId.Length
                            ? RevitCompat.FeetToMm(p.AsDouble())
                            : p.AsDouble())
                        : (p.StorageType == StorageType.Integer ? p.AsInteger() : double.NaN);
                    if (double.IsNaN(actualNum)) return false;
                    return op.ToLowerInvariant() switch
                    {
                        "gt" => actualNum > expNum,
                        "gte" => actualNum >= expNum,
                        "lt" => actualNum < expNum,
                        "lte" => actualNum <= expNum,
                        _ => false
                    };
                default: // equals
                    return string.Equals(actualStr, exp, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}

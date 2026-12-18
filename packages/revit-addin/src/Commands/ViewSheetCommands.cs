using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Newtonsoft.Json.Linq;
using RevitMCP.Addin.Bridge;
using RevitMCP.Addin.Core;

namespace RevitMCP.Addin.Commands
{
    /// <summary>
    /// Documentation, Views, Sheets, Viewports, Annotations (Text, Detail Lines, Tags, Dimensions),
    /// Graphic Overrides, and View Image Export (for multimodal AI visual verification).
    /// </summary>
    public static class ViewSheetCommands
    {
        public static void Register(CommandRouter router)
        {
            router.Register("list_views", ListViews);
            router.Register("create_view", CreateView);
            router.Register("list_sheets", ListSheets);
            router.Register("create_sheet", CreateSheet);
            router.Register("place_viewport", PlaceViewport);
            router.Register("create_annotation", CreateAnnotation);
            router.Register("override_graphics", OverrideGraphics);
            router.Register("export_view_image", ExportViewImage);
        }

        private static object ListViews(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            string? viewTypeFilter = ctx.Params["viewType"]?.Value<string>();
            bool includeTemplates = ctx.Params["includeTemplates"]?.Value<bool>() ?? false;

            var views = new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => (includeTemplates || !v.IsTemplate) &&
                            v.ViewType != ViewType.DrawingSheet &&
                            v.ViewType != ViewType.Internal &&
                            v.ViewType != ViewType.ProjectBrowser &&
                            v.ViewType != ViewType.SystemBrowser)
                .Where(v => string.IsNullOrWhiteSpace(viewTypeFilter) ||
                            string.Equals(v.ViewType.ToString(), viewTypeFilter, StringComparison.OrdinalIgnoreCase))
                .OrderBy(v => v.ViewType.ToString())
                .ThenBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
                .Select(v => new
                {
                    id = v.Id.GetIdValue(),
                    name = v.Name,
                    viewType = v.ViewType.ToString(),
                    scale = v.Scale,
                    isTemplate = v.IsTemplate,
                    levelName = v.GenLevel?.Name,
                    viewRange = RevitCompat.SerializeViewRange(v)
                })
                .ToList();

            return new { count = views.Count, views };
        }

        private static object CreateView(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            string kind = (ctx.Params["kind"]?.Value<string>() ?? "FloorPlan").Trim();
            string? name = ctx.Params["name"]?.Value<string>();
            int? scale = ctx.Params["scale"]?.Value<int?>();

            View createdView;

            using (var tx = new Transaction(doc, $"Revit MCP: Create {kind} View"))
            {
                tx.Start();

                if (string.Equals(kind, "3D", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(kind, "ThreeD", StringComparison.OrdinalIgnoreCase))
                {
                    ViewFamilyType vft = FindViewFamilyType(doc, ViewFamily.ThreeDimensional);
                    createdView = View3D.CreateIsometric(doc, vft.Id);
                }
                else if (string.Equals(kind, "CeilingPlan", StringComparison.OrdinalIgnoreCase))
                {
                    Level level = RevitCompat.FindLevel(doc, ctx.Params["levelName"]?.Value<string>(), ctx.Params["levelId"]?.Value<long?>())
                        ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Level not found for CeilingPlan.");
                    ViewFamilyType vft = FindViewFamilyType(doc, ViewFamily.CeilingPlan);
                    createdView = ViewPlan.Create(doc, vft.Id, level.Id);
                }
                else if (string.Equals(kind, "Section", StringComparison.OrdinalIgnoreCase))
                {
                    XYZ start = RevitCompat.ParsePointMm(ctx.Params["start"]);
                    XYZ end = RevitCompat.ParsePointMm(ctx.Params["end"]);
                    double depthMm = ctx.Params["depthMm"]?.Value<double>() ?? 5000.0;
                    double minZMm = ctx.Params["minZMm"]?.Value<double>() ?? -1000.0;
                    double maxZMm = ctx.Params["maxZMm"]?.Value<double>() ?? 10000.0;

                    XYZ dir = (end - start).Normalize();
                    XYZ up = XYZ.BasisZ;
                    XYZ viewDir = dir.CrossProduct(up).Normalize();
                    XYZ mid = (start + end) * 0.5;
                    double halfWidth = start.DistanceTo(end) * 0.5;

                    Transform t = Transform.Identity;
                    t.Origin = new XYZ(mid.X, mid.Y, 0);
                    t.BasisX = dir;
                    t.BasisY = up;
                    t.BasisZ = viewDir;

                    var box = new BoundingBoxXYZ
                    {
                        Transform = t,
                        Min = new XYZ(-halfWidth, RevitCompat.MmToFeet(minZMm), 0),
                        Max = new XYZ(halfWidth, RevitCompat.MmToFeet(maxZMm), RevitCompat.MmToFeet(depthMm))
                    };

                    ViewFamilyType vft = FindViewFamilyType(doc, ViewFamily.Section);
                    createdView = ViewSection.CreateSection(doc, vft.Id, box);
                }
                else // FloorPlan
                {
                    Level level = RevitCompat.FindLevel(doc, ctx.Params["levelName"]?.Value<string>(), ctx.Params["levelId"]?.Value<long?>())
                        ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Level not found for FloorPlan.");
                    ViewFamilyType vft = FindViewFamilyType(doc, ViewFamily.FloorPlan);
                    createdView = ViewPlan.Create(doc, vft.Id, level.Id);
                }

                if (!string.IsNullOrWhiteSpace(name))
                {
                    createdView.Name = name;
                }

                if (scale.HasValue && scale.Value > 0)
                {
                    createdView.Scale = scale.Value;
                }

                tx.Commit();
            }

            return new
            {
                id = createdView.Id.GetIdValue(),
                name = createdView.Name,
                viewType = createdView.ViewType.ToString(),
                scale = createdView.Scale
            };
        }

        private static object ListSheets(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            var sheets = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSheet))
                .Cast<ViewSheet>()
                .OrderBy(s => s.SheetNumber, StringComparer.OrdinalIgnoreCase)
                .Select(s =>
                {
                    var vpIds = s.GetAllViewports();
                    var viewports = vpIds.Select(vpId =>
                    {
                        Viewport? vp = doc.GetElement(vpId) as Viewport;
                        View? v = vp != null ? doc.GetElement(vp.ViewId) as View : null;
                        return new
                        {
                            viewportId = vpId.GetIdValue(),
                            viewId = vp?.ViewId.GetIdValue(),
                            viewName = v?.Name,
                            centerMm = vp != null ? RevitCompat.SerializePointMm(vp.GetBoxCenter()) : null
                        };
                    }).ToList();

                    return new
                    {
                        id = s.Id.GetIdValue(),
                        sheetNumber = s.SheetNumber,
                        sheetName = s.Name,
                        viewportCount = viewports.Count,
                        viewports
                    };
                })
                .ToList();

            return new { count = sheets.Count, sheets };
        }

        private static object CreateSheet(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            string sheetNumber = ctx.Params["sheetNumber"]?.Value<string>()
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Missing 'sheetNumber'.");
            string sheetName = ctx.Params["sheetName"]?.Value<string>()
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Missing 'sheetName'.");
            string? titleBlockName = ctx.Params["titleBlockName"]?.Value<string>();

            FamilySymbol? titleBlock = RevitCompat.FindFamilySymbol(doc, BuiltInCategory.OST_TitleBlocks, titleBlockName, titleBlockName)
                ?? new FilteredElementCollector(doc)
                    .OfCategory(BuiltInCategory.OST_TitleBlocks)
                    .OfClass(typeof(FamilySymbol))
                    .Cast<FamilySymbol>()
                    .FirstOrDefault();

            ElementId tbId = titleBlock?.Id ?? ElementId.InvalidElementId;

            ViewSheet sheet;
            using (var tx = new Transaction(doc, "Revit MCP: Create Sheet"))
            {
                tx.Start();
                sheet = ViewSheet.Create(doc, tbId);
                sheet.SheetNumber = sheetNumber;
                sheet.Name = sheetName;
                tx.Commit();
            }

            return new
            {
                id = sheet.Id.GetIdValue(),
                sheetNumber = sheet.SheetNumber,
                sheetName = sheet.Name,
                titleBlock = titleBlock != null ? $"{titleBlock.FamilyName} : {titleBlock.Name}" : "None"
            };
        }

        private static object PlaceViewport(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            long sheetId = ctx.Params["sheetId"]?.Value<long>()
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Missing 'sheetId'.");
            long viewId = ctx.Params["viewId"]?.Value<long>()
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Missing 'viewId'.");

            XYZ pt = ctx.Params["point"] != null
                ? RevitCompat.ParsePointMm(ctx.Params["point"])
                : new XYZ(RevitCompat.MmToFeet(200), RevitCompat.MmToFeet(150), 0);

            ElementId sId = RevitCompat.ToElementId(sheetId);
            ElementId vId = RevitCompat.ToElementId(viewId);

            if (!Viewport.CanAddViewToSheet(doc, sId, vId))
            {
                throw new RevitCommandException(
                    JsonRpcErrorCodes.RevitApiError,
                    $"View {viewId} cannot be added to Sheet {sheetId} (it may already be placed on another sheet or be a non-placeable view).");
            }

            Viewport vp;
            using (var tx = new Transaction(doc, "Revit MCP: Place Viewport"))
            {
                tx.Start();
                vp = Viewport.Create(doc, sId, vId, new XYZ(pt.X, pt.Y, 0));
                tx.Commit();
            }

            return new
            {
                viewportId = vp.Id.GetIdValue(),
                sheetId,
                viewId,
                centerMm = RevitCompat.SerializePointMm(vp.GetBoxCenter())
            };
        }

        private static object CreateAnnotation(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            string kind = (ctx.Params["kind"]?.Value<string>() ?? "text_note").Trim().ToLowerInvariant();
            View targetView = ResolveView(doc, ctx.Params["viewId"]?.Value<long?>());

            using (var tx = new Transaction(doc, $"Revit MCP: Create {kind}"))
            {
                tx.Start();

                switch (kind)
                {
                    case "text_note":
                    {
                        string text = ctx.Params["text"]?.Value<string>()
                            ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Missing 'text' for text_note.");
                        XYZ pt = RevitCompat.ParsePointMm(ctx.Params["point"]);
                        ElementId textTypeId = doc.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType);
                        TextNote note = TextNote.Create(doc, targetView.Id, pt, text, textTypeId);
                        tx.Commit();
                        return new { kind, id = note.Id.GetIdValue(), viewId = targetView.Id.GetIdValue(), text };
                    }

                    case "detail_line":
                    {
                        XYZ start = RevitCompat.ParsePointMm(ctx.Params["start"]);
                        XYZ end = RevitCompat.ParsePointMm(ctx.Params["end"]);
                        Line line = Line.CreateBound(start, end);
                        DetailCurve dc = doc.Create.NewDetailCurve(targetView, line);
                        tx.Commit();
                        return new { kind, id = dc.Id.GetIdValue(), viewId = targetView.Id.GetIdValue(), lengthMm = RevitCompat.FeetToMm(line.Length) };
                    }

                    case "tag":
                    {
                        long targetId = ctx.Params["targetElementId"]?.Value<long>()
                            ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Missing 'targetElementId' for tag.");
                        Element target = doc.GetElement(RevitCompat.ToElementId(targetId))
                            ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, $"Target element {targetId} not found.");
                        bool addLeader = ctx.Params["addLeader"]?.Value<bool>() ?? true;

                        XYZ tagPoint;
                        if (ctx.Params["point"] != null)
                        {
                            tagPoint = RevitCompat.ParsePointMm(ctx.Params["point"]);
                        }
                        else
                        {
                            BoundingBoxXYZ? bb = target.get_BoundingBox(targetView) ?? target.get_BoundingBox(null);
                            tagPoint = bb != null ? (bb.Min + bb.Max) * 0.5 : XYZ.Zero;
                        }

                        IndependentTag tag = IndependentTag.Create(
                            doc,
                            targetView.Id,
                            new Reference(target),
                            addLeader,
                            TagMode.TM_ADDBY_CATEGORY,
                            TagOrientation.Horizontal,
                            tagPoint);
                        tx.Commit();
                        return new { kind, id = tag.Id.GetIdValue(), targetElementId = targetId, viewId = targetView.Id.GetIdValue() };
                    }

                    case "dimension":
                    {
                        JArray refIds = ctx.Params["referenceElementIds"] as JArray
                            ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Missing 'referenceElementIds' (2+ grid/wall/line IDs) for dimension.");
                        XYZ start = RevitCompat.ParsePointMm(ctx.Params["start"]);
                        XYZ end = RevitCompat.ParsePointMm(ctx.Params["end"]);

                        var refArray = new ReferenceArray();
                        foreach (JToken tok in refIds)
                        {
                            Element? el = doc.GetElement(RevitCompat.ToElementId(tok.Value<long>()));
                            if (el == null) continue;
                            if (el is Grid g)
                                refArray.Append(new Reference(g));
                            else if (el is CurveElement ce)
                                refArray.Append(ce.GeometryCurve.Reference);
                            else
                                refArray.Append(new Reference(el));
                        }

                        if (refArray.Size < 2)
                        {
                            throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Dimension requires at least 2 valid referenceable elements (e.g., Grids or Detail/Model Lines).");
                        }

                        Line dimLine = Line.CreateBound(start, end);
                        Dimension dim = doc.Create.NewDimension(targetView, dimLine, refArray);
                        tx.Commit();
                        return new
                        {
                            kind,
                            id = dim.Id.GetIdValue(),
                            viewId = targetView.Id.GetIdValue(),
                            valueMm = dim.Value.HasValue ? RevitCompat.FeetToMm(dim.Value.Value) : (double?)null
                        };
                    }

                    default:
                        throw new RevitCommandException(
                            JsonRpcErrorCodes.InvalidParams,
                            $"Unsupported annotation kind '{kind}'. Use 'text_note', 'detail_line', 'tag', or 'dimension'.");
                }
            }
        }

        private static object OverrideGraphics(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            View targetView = ResolveView(doc, ctx.Params["viewId"]?.Value<long?>());
            string action = (ctx.Params["action"]?.Value<string>() ?? "color").Trim().ToLowerInvariant();

            if (action == "reset_temporary")
            {
                using (var tx = new Transaction(doc, "Revit MCP: Reset Temporary Hide/Isolate"))
                {
                    tx.Start();
                    targetView.DisableTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate);
                    tx.Commit();
                }
                return new { action, viewId = targetView.Id.GetIdValue(), ok = true };
            }

            List<long> rawIds = DocumentQueryCommands.ExtractElementIds(ctx.Params);
            var ids = rawIds
                .Select(RevitCompat.ToElementId)
                .Where(eid => doc.GetElement(eid) != null)
                .ToList();

            if (ids.Count == 0)
            {
                throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "No valid elements found for graphic override.");
            }

            using (var tx = new Transaction(doc, $"Revit MCP: Override Graphics ({action})"))
            {
                tx.Start();

                switch (action)
                {
                    case "hide":
                        targetView.HideElements(ids);
                        break;
                    case "unhide":
                        targetView.UnhideElements(ids);
                        break;
                    case "isolate":
                        targetView.IsolateElementsTemporary(ids);
                        break;
                    case "reset":
                        var empty = new OverrideGraphicSettings();
                        foreach (ElementId id in ids) targetView.SetElementOverrides(id, empty);
                        break;
                    default: // "color"
                    {
                        var ogs = new OverrideGraphicSettings();
                        if (ctx.Params["colorRgb"] is JArray rgb && rgb.Count >= 3)
                        {
                            byte r = (byte)Math.Max(0, Math.Min(255, rgb[0].Value<int>()));
                            byte g = (byte)Math.Max(0, Math.Min(255, rgb[1].Value<int>()));
                            byte b = (byte)Math.Max(0, Math.Min(255, rgb[2].Value<int>()));
                            var color = new Color(r, g, b);

                            ogs.SetProjectionLineColor(color);
                            ogs.SetSurfaceForegroundPatternColor(color);
                            ogs.SetCutForegroundPatternColor(color);

                            FillPatternElement? solidFill = new FilteredElementCollector(doc)
                                .OfClass(typeof(FillPatternElement))
                                .Cast<FillPatternElement>()
                                .FirstOrDefault(fp => fp.GetFillPattern().IsSolidFill);

                            if (solidFill != null)
                            {
                                ogs.SetSurfaceForegroundPatternId(solidFill.Id);
                                ogs.SetCutForegroundPatternId(solidFill.Id);
                            }
                        }

                        if (ctx.Params["transparency"] != null)
                        {
                            int t = Math.Max(0, Math.Min(100, ctx.Params["transparency"]!.Value<int>()));
                            ogs.SetSurfaceTransparency(t);
                        }

                        if (ctx.Params["halftone"] != null)
                        {
                            ogs.SetHalftone(ctx.Params["halftone"]!.Value<bool>());
                        }

                        foreach (ElementId id in ids)
                        {
                            targetView.SetElementOverrides(id, ogs);
                        }
                        break;
                    }
                }

                tx.Commit();
            }

            return new
            {
                action,
                viewId = targetView.Id.GetIdValue(),
                viewName = targetView.Name,
                affectedCount = ids.Count
            };
        }

        private static object ExportViewImage(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            View targetView = ResolveView(doc, ctx.Params["viewId"]?.Value<long?>());
            int pixelSize = Math.Max(256, Math.Min(ctx.Params["pixelSize"]?.Value<int>() ?? 1280, 4096));
            bool includeBase64 = ctx.Params["includeBase64"]?.Value<bool>() ?? true;

            string outDir = Path.Combine(Path.GetTempPath(), "RevitMCP_Exports");
            Directory.CreateDirectory(outDir);

            string baseName = $"view_{targetView.Id.GetIdValue()}_{DateTime.Now:yyyyMMdd_HHmmss}";
            string prefixPath = Path.Combine(outDir, baseName);

            var options = new ImageExportOptions
            {
                ZoomType = ZoomFitType.FitToPage,
                PixelSize = pixelSize,
                ImageResolution = ImageResolution.DPI_150,
                FitDirection = FitDirectionType.Horizontal,
                ExportRange = ExportRange.SetOfViews,
                HLRandWFViewsFileType = ImageFileType.PNG,
                ShadowViewsFileType = ImageFileType.PNG,
                FilePath = prefixPath
            };
            options.SetViewsAndSheets(new List<ElementId> { targetView.Id });

            doc.ExportImage(options);

            // Revit appends view name suffix to exported PNG filename
            string? exportedFile = Directory
                .GetFiles(outDir, $"{baseName}*.png")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();

            if (string.IsNullOrEmpty(exportedFile) || !File.Exists(exportedFile))
            {
                throw new RevitCommandException(JsonRpcErrorCodes.RevitApiError, "Revit completed ExportImage but no PNG output file was found.");
            }

            string? base64 = null;
            long fileSize = new FileInfo(exportedFile).Length;
            if (includeBase64 && fileSize <= 8 * 1024 * 1024)
            {
                base64 = Convert.ToBase64String(File.ReadAllBytes(exportedFile));
            }

            return new
            {
                viewId = targetView.Id.GetIdValue(),
                viewName = targetView.Name,
                filePath = exportedFile,
                fileSizeBytes = fileSize,
                mimeType = "image/png",
                base64
            };
        }

        // --- Helpers ---

        private static View ResolveView(Document doc, long? viewId)
        {
            if (viewId.HasValue)
            {
                View? v = doc.GetElement(RevitCompat.ToElementId(viewId.Value)) as View;
                if (v == null)
                    throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, $"View {viewId.Value} not found.");
                return v;
            }

            if (doc.ActiveView == null)
                throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "No active view and no 'viewId' provided.");
            return doc.ActiveView;
        }

        private static ViewFamilyType FindViewFamilyType(Document doc, ViewFamily family)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .FirstOrDefault(vft => vft.ViewFamily == family)
                ?? throw new RevitCommandException(JsonRpcErrorCodes.RevitApiError, $"No ViewFamilyType found for {family}.");
        }
    }
}

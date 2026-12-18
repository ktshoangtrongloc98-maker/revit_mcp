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
    /// Element modification commands: Move, Rotate, Copy (with linear array), and Delete.
    /// Every operation executes inside a named Revit Transaction so Ctrl+Z works cleanly.
    /// </summary>
    public static class ModifyCommands
    {
        public static void Register(CommandRouter router)
        {
            router.Register("move_elements", MoveElements);
            router.Register("rotate_elements", RotateElements);
            router.Register("copy_elements", CopyElements);
            router.Register("delete_elements", DeleteElements);
        }

        private static object MoveElements(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            List<ElementId> ids = ResolveValidIds(doc, DocumentQueryCommands.ExtractElementIds(ctx.Params));

            double dx = RevitCompat.ParseLengthMm(ctx.Params["dxMm"]);
            double dy = RevitCompat.ParseLengthMm(ctx.Params["dyMm"]);
            double dz = RevitCompat.ParseLengthMm(ctx.Params["dzMm"]);
            XYZ translation = new XYZ(RevitCompat.MmToFeet(dx), RevitCompat.MmToFeet(dy), RevitCompat.MmToFeet(dz));

            using (var tx = new Transaction(doc, "Revit MCP: Move Elements"))
            {
                tx.Start();
                ElementTransformUtils.MoveElements(doc, ids, translation);
                tx.Commit();
            }

            return new
            {
                movedCount = ids.Count,
                elementIds = ids.Select(id => id.GetIdValue()).ToList(),
                translationMm = new { dx, dy, dz }
            };
        }

        private static object RotateElements(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            List<ElementId> ids = ResolveValidIds(doc, DocumentQueryCommands.ExtractElementIds(ctx.Params));

            double angleDegrees = ctx.Params["angleDegrees"]?.Value<double>()
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Missing 'angleDegrees'.");

            XYZ origin;
            if (ctx.Params["origin"] != null)
            {
                origin = RevitCompat.ParsePointMm(ctx.Params["origin"]);
            }
            else
            {
                // Default to center of first element's bounding box
                BoundingBoxXYZ? bb = doc.GetElement(ids[0])?.get_BoundingBox(null);
                origin = bb != null ? (bb.Min + bb.Max) * 0.5 : XYZ.Zero;
            }

            Line axis = Line.CreateBound(origin, origin + XYZ.BasisZ);
            double radians = RevitCompat.DegreesToRadians(angleDegrees);

            using (var tx = new Transaction(doc, "Revit MCP: Rotate Elements"))
            {
                tx.Start();
                ElementTransformUtils.RotateElements(doc, ids, axis, radians);
                tx.Commit();
            }

            return new
            {
                rotatedCount = ids.Count,
                elementIds = ids.Select(id => id.GetIdValue()).ToList(),
                angleDegrees,
                originMm = RevitCompat.SerializePointMm(origin)
            };
        }

        private static object CopyElements(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            List<ElementId> ids = ResolveValidIds(doc, DocumentQueryCommands.ExtractElementIds(ctx.Params));

            double dx = RevitCompat.ParseLengthMm(ctx.Params["dxMm"]);
            double dy = RevitCompat.ParseLengthMm(ctx.Params["dyMm"]);
            double dz = RevitCompat.ParseLengthMm(ctx.Params["dzMm"]);
            int count = Math.Max(1, Math.Min(ctx.Params["count"]?.Value<int>() ?? 1, 100));

            XYZ step = new XYZ(RevitCompat.MmToFeet(dx), RevitCompat.MmToFeet(dy), RevitCompat.MmToFeet(dz));
            var createdIds = new List<long>();

            using (var tx = new Transaction(doc, "Revit MCP: Copy Elements"))
            {
                tx.Start();
                for (int i = 1; i <= count; i++)
                {
                    ICollection<ElementId> copied = ElementTransformUtils.CopyElements(doc, ids, step * i);
                    createdIds.AddRange(copied.Select(id => id.GetIdValue()));
                }
                tx.Commit();
            }

            return new
            {
                sourceCount = ids.Count,
                copies = count,
                createdCount = createdIds.Count,
                createdElementIds = createdIds
            };
        }

        private static object DeleteElements(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            List<ElementId> ids = ResolveValidIds(doc, DocumentQueryCommands.ExtractElementIds(ctx.Params));

            if (ctx.Settings.ConfirmDestructiveActions)
            {
                var td = new TaskDialog("HTL TOOL - Revit MCP Confirm Delete")
                {
                    MainInstruction = $"AI yêu cầu xóa {ids.Count} đối tượng trong Revit",
                    MainContent = $"Element IDs: {string.Join(", ", ids.Take(15).Select(id => id.GetIdValue()))}" +
                                  (ids.Count > 15 ? $" ... (+{ids.Count - 15} more)" : ""),
                    CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No,
                    DefaultButton = TaskDialogResult.No
                };

                if (td.Show() != TaskDialogResult.Yes)
                {
                    throw new RevitCommandException(
                        JsonRpcErrorCodes.PermissionDenied,
                        "User declined element deletion in Revit confirmation dialog.");
                }
            }

            ICollection<ElementId> deleted;
            using (var tx = new Transaction(doc, "Revit MCP: Delete Elements"))
            {
                tx.Start();
                deleted = doc.Delete(ids);
                tx.Commit();
            }

            return new
            {
                requestedCount = ids.Count,
                deletedTotalCount = deleted.Count,
                deletedElementIds = deleted.Select(id => id.GetIdValue()).ToList()
            };
        }

        private static List<ElementId> ResolveValidIds(Document doc, List<long> rawIds)
        {
            var valid = new List<ElementId>();
            foreach (long idVal in rawIds)
            {
                ElementId eid = RevitCompat.ToElementId(idVal);
                if (doc.GetElement(eid) != null) valid.Add(eid);
            }

            if (valid.Count == 0)
            {
                throw new RevitCommandException(
                    JsonRpcErrorCodes.InvalidParams,
                    "None of the specified element IDs exist in the active document.");
            }
            return valid;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Newtonsoft.Json.Linq;
using RevitMCP.Addin.Bridge;
using RevitMCP.Addin.Core;

namespace RevitMCP.Addin.Commands
{
    /// <summary>
    /// Parameter read/batch-write, Schedule extraction, Room listing, and Model Warning audit commands.
    /// </summary>
    public static class ParameterAuditCommands
    {
        public static void Register(CommandRouter router)
        {
            router.Register("get_parameters", GetParameters);
            router.Register("set_parameters", SetParameters);
            router.Register("list_schedules", ListSchedules);
            router.Register("get_schedule_data", GetScheduleData);
            router.Register("list_rooms", ListRooms);
            router.Register("get_warnings", GetWarnings);
        }

        private static object GetParameters(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            long elementId = ctx.Params["elementId"]?.Value<long>()
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Missing 'elementId'.");

            Element? el = doc.GetElement(RevitCompat.ToElementId(elementId))
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, $"Element {elementId} not found.");

            var namesFilter = ctx.Params["parameterNames"] is JArray arr
                ? new HashSet<string>(arr.Select(t => t.ToString()), StringComparer.OrdinalIgnoreCase)
                : null;

            bool includeType = ctx.Params["includeTypeParameters"]?.Value<bool>() ?? true;

            var instanceParams = el.Parameters
                .Cast<Parameter>()
                .Where(p => p.Definition != null && (namesFilter == null || namesFilter.Contains(p.Definition.Name)))
                .OrderBy(p => p.Definition.Name, StringComparer.OrdinalIgnoreCase)
                .Select(RevitCompat.SerializeParameter)
                .ToList();

            ElementType? elType = doc.GetElement(el.GetTypeId()) as ElementType;
            var typeParams = includeType && elType != null
                ? elType.Parameters
                    .Cast<Parameter>()
                    .Where(p => p.Definition != null && (namesFilter == null || namesFilter.Contains(p.Definition.Name)))
                    .OrderBy(p => p.Definition.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(RevitCompat.SerializeParameter)
                    .ToList()
                : new List<object>();

            return new
            {
                elementId,
                name = el.Name,
                category = el.Category?.Name,
                instanceParameters = instanceParams,
                typeParameters = typeParams
            };
        }

        private static object SetParameters(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            JArray updates = ctx.Params["updates"] as JArray
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Missing 'updates' array.");

            if (updates.Count == 0)
            {
                return new { updatedCount = 0, errors = Array.Empty<object>() };
            }

            string txName = ctx.Params["transactionName"]?.Value<string>() ?? "Revit MCP: Update Parameters";
            int updatedCount = 0;
            var errors = new List<object>();

            using (var tx = new Transaction(doc, txName))
            {
                tx.Start();

                foreach (JObject item in updates.OfType<JObject>())
                {
                    long? elId = item["elementId"]?.Value<long?>();
                    string? paramName = item["parameterName"]?.Value<string>();
                    JToken? valToken = item["value"];
                    bool isTypeParam = item["isTypeParameter"]?.Value<bool>() ?? false;

                    if (!elId.HasValue || string.IsNullOrWhiteSpace(paramName) || valToken == null)
                    {
                        errors.Add(new { elementId = elId, parameterName = paramName, error = "Each update requires elementId, parameterName, and value." });
                        continue;
                    }

                    Element? el = doc.GetElement(RevitCompat.ToElementId(elId.Value));
                    if (el == null)
                    {
                        errors.Add(new { elementId = elId, parameterName = paramName, error = "Element not found." });
                        continue;
                    }

                    Element target = isTypeParam
                        ? (doc.GetElement(el.GetTypeId()) ?? el)
                        : el;

                    Parameter? param = target.LookupParameter(paramName);
                    if (param == null && !isTypeParam)
                    {
                        // Convenience fallback to type parameter if caller didn't explicitly flag it
                        Element? typeEl = doc.GetElement(el.GetTypeId());
                        param = typeEl?.LookupParameter(paramName);
                    }

                    if (param == null)
                    {
                        errors.Add(new { elementId = elId, parameterName = paramName, error = $"Parameter '{paramName}' not found on element." });
                        continue;
                    }

                    if (RevitCompat.TrySetParameterValue(param, valToken, out string err))
                    {
                        updatedCount++;
                    }
                    else
                    {
                        errors.Add(new { elementId = elId, parameterName = paramName, error = err });
                    }
                }

                tx.Commit();
            }

            return new
            {
                updatedCount,
                errorCount = errors.Count,
                errors
            };
        }

        private static object ListSchedules(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            var schedules = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSchedule))
                .Cast<ViewSchedule>()
                .Where(s => !s.IsTitleblockRevisionSchedule && !s.IsInternalKeynoteSchedule)
                .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .Select(s =>
                {
                    TableSectionData body = s.GetTableData().GetSectionData(SectionType.Body);
                    return new
                    {
                        id = s.Id.GetIdValue(),
                        name = s.Name,
                        rowCount = body.NumberOfRows,
                        columnCount = body.NumberOfColumns
                    };
                })
                .ToList();

            return new { count = schedules.Count, schedules };
        }

        private static object GetScheduleData(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            long? scheduleId = ctx.Params["scheduleId"]?.Value<long?>();
            string? scheduleName = ctx.Params["scheduleName"]?.Value<string>();
            int maxRows = Math.Max(1, Math.Min(ctx.Params["maxRows"]?.Value<int>() ?? 500, 5000));

            ViewSchedule? schedule = null;
            if (scheduleId.HasValue)
            {
                schedule = doc.GetElement(RevitCompat.ToElementId(scheduleId.Value)) as ViewSchedule;
            }
            else if (!string.IsNullOrWhiteSpace(scheduleName))
            {
                var all = new FilteredElementCollector(doc).OfClass(typeof(ViewSchedule)).Cast<ViewSchedule>().ToList();
                schedule = all.FirstOrDefault(s => string.Equals(s.Name, scheduleName, StringComparison.OrdinalIgnoreCase))
                    ?? all.FirstOrDefault(s => s.Name.IndexOf(scheduleName, StringComparison.OrdinalIgnoreCase) >= 0);
            }

            if (schedule == null)
            {
                throw new RevitCommandException(
                    JsonRpcErrorCodes.InvalidParams,
                    "Schedule not found. Specify valid 'scheduleId' or 'scheduleName'.");
            }

            TableData td = schedule.GetTableData();
            TableSectionData body = td.GetSectionData(SectionType.Body);

            int totalRows = body.NumberOfRows;
            int totalCols = body.NumberOfColumns;

            var rows = new List<List<string>>();
            int rowsToRead = Math.Min(totalRows, maxRows);
            for (int r = 0; r < rowsToRead; r++)
            {
                var rowValues = new List<string>(totalCols);
                for (int c = 0; c < totalCols; c++)
                {
                    rowValues.Add(schedule.GetCellText(SectionType.Body, r, c) ?? string.Empty);
                }
                rows.Add(rowValues);
            }

            List<string> headers = rows.Count > 0 ? rows[0] : new List<string>();
            List<List<string>> dataRows = rows.Count > 1 ? rows.Skip(1).ToList() : new List<List<string>>();

            return new
            {
                scheduleId = schedule.Id.GetIdValue(),
                scheduleName = schedule.Name,
                totalRows,
                totalColumns = totalCols,
                truncated = totalRows > maxRows,
                headers,
                rows = dataRows
            };
        }

        private static object ListRooms(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            string? levelName = ctx.Params["levelName"]?.Value<string>();

            var rooms = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Rooms)
                .WhereElementIsNotElementType()
                .OfType<Room>()
                .Where(r => string.IsNullOrWhiteSpace(levelName) ||
                            (r.Level?.Name?.IndexOf(levelName, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0)
                .Select(r =>
                {
                    string status = r.Location == null
                        ? "Unplaced"
                        : (r.Area <= 0 ? "NotEnclosedOrRedundant" : "Placed");

                    return new
                    {
                        id = r.Id.GetIdValue(),
                        number = r.Number,
                        name = r.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? r.Name,
                        levelName = r.Level?.Name,
                        status,
                        areaSqM = RevitCompat.SqFeetToSqMeters(r.Area),
                        perimeterMm = RevitCompat.FeetToMm(r.Perimeter),
                        volumeCuM = RevitCompat.CuFeetToCuMeters(r.Volume),
                        department = r.get_Parameter(BuiltInParameter.ROOM_DEPARTMENT)?.AsString() ?? string.Empty,
                        location = r.Location is LocationPoint lp ? RevitCompat.SerializePointMm(lp.Point) : null
                    };
                })
                .ToList();

            return new
            {
                count = rooms.Count,
                totalAreaSqM = Math.Round(rooms.Sum(r => r.areaSqM), 2),
                rooms
            };
        }

        private static object GetWarnings(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            int limit = Math.Max(1, Math.Min(ctx.Params["limit"]?.Value<int>() ?? 200, 1000));

            IList<FailureMessage> warnings = doc.GetWarnings();
            var grouped = warnings
                .GroupBy(w => w.GetDescriptionText())
                .OrderByDescending(g => g.Count())
                .Select(g => new
                {
                    description = g.Key,
                    severity = g.First().GetSeverity().ToString(),
                    count = g.Count(),
                    sampleElementIds = g
                        .SelectMany(w => w.GetFailingElements())
                        .Select(id => id.GetIdValue())
                        .Distinct()
                        .Take(20)
                        .ToList()
                })
                .Take(limit)
                .ToList();

            return new
            {
                totalWarnings = warnings.Count,
                uniqueTypes = grouped.Count,
                warnings = grouped
            };
        }
    }
}

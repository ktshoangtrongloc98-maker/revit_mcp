using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.DB.Structure;
using Newtonsoft.Json.Linq;
using RevitMCP.Addin.Bridge;
using RevitMCP.Addin.Core;

namespace RevitMCP.Addin.Commands
{
    /// <summary>
    /// Direct 3D/2D BIM modeling commands: Levels, Grids, Walls, Floors, Columns, Beams,
    /// Hosted Doors/Windows, Generic Family Instances, Rooms, and Model Lines.
    /// All coordinates and lengths are in millimeters (mm).
    /// </summary>
    public static class ModelingCommands
    {
        public static void Register(CommandRouter router)
        {
            router.Register("create_level", CreateLevel);
            router.Register("create_grid", CreateGrid);
            router.Register("create_wall", CreateWall);
            router.Register("create_floor", CreateFloor);
            router.Register("create_column", CreateColumn);
            router.Register("create_beam", CreateBeam);
            router.Register("place_hosted_family", PlaceHostedFamily);
            router.Register("place_family_instance", PlaceFamilyInstance);
            router.Register("create_room", CreateRoom);
            router.Register("create_model_lines", CreateModelLines);
        }

        private static object CreateLevel(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            double elevationMm = ctx.Params["elevationMm"]?.Value<double>()
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Missing 'elevationMm'.");
            string? name = ctx.Params["name"]?.Value<string>();
            bool createFloorPlan = ctx.Params["createFloorPlan"]?.Value<bool>() ?? true;

            Level createdLevel;
            ViewPlan? createdPlan = null;

            using (var tx = new Transaction(doc, "Revit MCP: Create Level"))
            {
                tx.Start();
                createdLevel = Level.Create(doc, RevitCompat.MmToFeet(elevationMm));
                if (!string.IsNullOrWhiteSpace(name))
                {
                    createdLevel.Name = name;
                }

                if (createFloorPlan)
                {
                    ViewFamilyType? floorPlanType = new FilteredElementCollector(doc)
                        .OfClass(typeof(ViewFamilyType))
                        .Cast<ViewFamilyType>()
                        .FirstOrDefault(vft => vft.ViewFamily == ViewFamily.FloorPlan);

                    if (floorPlanType != null)
                    {
                        createdPlan = ViewPlan.Create(doc, floorPlanType.Id, createdLevel.Id);
                    }
                }

                tx.Commit();
            }

            return new
            {
                id = createdLevel.Id.GetIdValue(),
                name = createdLevel.Name,
                elevationMm = RevitCompat.FeetToMm(createdLevel.Elevation),
                floorPlanViewId = createdPlan?.Id.GetIdValue(),
                floorPlanViewName = createdPlan?.Name
            };
        }

        private static object CreateGrid(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            JArray gridSpecs = ctx.Params["grids"] as JArray ?? new JArray(ctx.Params);
            var created = new List<object>();

            using (var tx = new Transaction(doc, "Revit MCP: Create Grid"))
            {
                tx.Start();
                foreach (JObject spec in gridSpecs.OfType<JObject>())
                {
                    XYZ start = RevitCompat.ParsePointMm(spec["start"]);
                    XYZ end = RevitCompat.ParsePointMm(spec["end"]);
                    string? name = spec["name"]?.Value<string>();

                    // Grids must be horizontal curves (same Z)
                    XYZ p0 = new XYZ(start.X, start.Y, 0);
                    XYZ p1 = new XYZ(end.X, end.Y, 0);

                    Grid grid;
                    if (spec["midPoint"] != null)
                    {
                        XYZ mid = RevitCompat.ParsePointMm(spec["midPoint"]);
                        Arc arc = Arc.Create(p0, p1, new XYZ(mid.X, mid.Y, 0));
                        grid = Grid.Create(doc, arc);
                    }
                    else
                    {
                        Line line = Line.CreateBound(p0, p1);
                        grid = Grid.Create(doc, line);
                    }

                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        grid.Name = name;
                    }

                    created.Add(new
                    {
                        id = grid.Id.GetIdValue(),
                        name = grid.Name,
                        isCurved = grid.IsCurved
                    });
                }
                tx.Commit();
            }

            return new { count = created.Count, grids = created };
        }

        private static object CreateWall(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            JArray wallSpecs = ctx.Params["walls"] as JArray ?? new JArray(ctx.Params);

            var allWallTypes = new FilteredElementCollector(doc)
                .OfClass(typeof(WallType))
                .Cast<WallType>()
                .Where(wt => wt.Kind == WallKind.Basic || wt.Kind == WallKind.Curtain || wt.Kind == WallKind.Stacked)
                .ToList();

            if (allWallTypes.Count == 0)
            {
                throw new RevitCommandException(JsonRpcErrorCodes.RevitApiError, "No WallTypes exist in the active document.");
            }

            var created = new List<object>();

            using (var tx = new Transaction(doc, "Revit MCP: Create Wall"))
            {
                tx.Start();
                foreach (JObject spec in wallSpecs.OfType<JObject>())
                {
                    XYZ start = RevitCompat.ParsePointMm(spec["start"]);
                    XYZ end = RevitCompat.ParsePointMm(spec["end"]);
                    double heightMm = spec["heightMm"]?.Value<double>() ?? 3000.0;
                    double baseOffsetMm = spec["baseOffsetMm"]?.Value<double>() ?? 0.0;
                    bool structural = spec["structural"]?.Value<bool>() ?? false;
                    bool flip = spec["flip"]?.Value<bool>() ?? false;
                    string? levelName = spec["levelName"]?.Value<string>() ?? ctx.Params["levelName"]?.Value<string>();
                    long? levelId = spec["levelId"]?.Value<long?>() ?? ctx.Params["levelId"]?.Value<long?>();
                    string? wallTypeName = spec["wallTypeName"]?.Value<string>() ?? ctx.Params["wallTypeName"]?.Value<string>();

                    Level level = RevitCompat.FindLevel(doc, levelName, levelId)
                        ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, $"Level '{levelName}' not found.");

                    WallType wallType = ResolveWallType(allWallTypes, wallTypeName);

                    XYZ p0 = new XYZ(start.X, start.Y, level.Elevation);
                    XYZ p1 = new XYZ(end.X, end.Y, level.Elevation);
                    Curve curve;
                    if (spec["midPoint"] != null)
                    {
                        XYZ mid = RevitCompat.ParsePointMm(spec["midPoint"]);
                        curve = Arc.Create(p0, p1, new XYZ(mid.X, mid.Y, level.Elevation));
                    }
                    else
                    {
                        curve = Line.CreateBound(p0, p1);
                    }

                    Wall wall = Wall.Create(
                        doc,
                        curve,
                        wallType.Id,
                        level.Id,
                        RevitCompat.MmToFeet(heightMm),
                        RevitCompat.MmToFeet(baseOffsetMm),
                        flip,
                        structural);

                    created.Add(new
                    {
                        id = wall.Id.GetIdValue(),
                        wallType = wallType.Name,
                        levelName = level.Name,
                        lengthMm = RevitCompat.FeetToMm(curve.Length),
                        heightMm
                    });
                }
                tx.Commit();
            }

            return new { count = created.Count, walls = created };
        }

        private static object CreateFloor(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            JArray pointsArr = ctx.Params["boundaryPoints"] as JArray
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Missing 'boundaryPoints' array (at least 3 points in mm).");

            if (pointsArr.Count < 3)
            {
                throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "'boundaryPoints' must contain at least 3 points.");
            }

            Level level = RevitCompat.FindLevel(doc, ctx.Params["levelName"]?.Value<string>(), ctx.Params["levelId"]?.Value<long?>())
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Target level not found.");

            string? floorTypeName = ctx.Params["floorTypeName"]?.Value<string>();
            bool structural = ctx.Params["structural"]?.Value<bool>() ?? false;
            double offsetMm = ctx.Params["heightOffsetMm"]?.Value<double>() ?? 0.0;

            var floorTypes = new FilteredElementCollector(doc).OfClass(typeof(FloorType)).Cast<FloorType>().ToList();
            if (floorTypes.Count == 0)
            {
                throw new RevitCommandException(JsonRpcErrorCodes.RevitApiError, "No FloorTypes found in document.");
            }

            FloorType floorType = !string.IsNullOrWhiteSpace(floorTypeName)
                ? (floorTypes.FirstOrDefault(ft => string.Equals(ft.Name, floorTypeName, StringComparison.OrdinalIgnoreCase))
                   ?? floorTypes.FirstOrDefault(ft => ft.Name.IndexOf(floorTypeName, StringComparison.OrdinalIgnoreCase) >= 0)
                   ?? floorTypes.First())
                : floorTypes.First();

            var pts = pointsArr.Select(tok =>
            {
                XYZ p = RevitCompat.ParsePointMm(tok);
                return new XYZ(p.X, p.Y, level.Elevation);
            }).ToList();

            // Remove duplicate closing point if caller passed first==last
            if (pts.Count > 3 && pts[0].IsAlmostEqualTo(pts[pts.Count - 1]))
            {
                pts.RemoveAt(pts.Count - 1);
            }

            var loop = new CurveLoop();
            for (int i = 0; i < pts.Count; i++)
            {
                XYZ a = pts[i];
                XYZ b = pts[(i + 1) % pts.Count];
                loop.Append(Line.CreateBound(a, b));
            }

            Floor floor;
            using (var tx = new Transaction(doc, "Revit MCP: Create Floor"))
            {
                tx.Start();
                floor = Floor.Create(doc, new List<CurveLoop> { loop }, floorType.Id, level.Id, structural, null, 0.0);

                if (Math.Abs(offsetMm) > 1e-6)
                {
                    Parameter? pOff = floor.get_Parameter(BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM);
                    if (pOff != null && !pOff.IsReadOnly)
                    {
                        pOff.Set(RevitCompat.MmToFeet(offsetMm));
                    }
                }
                tx.Commit();
            }

            double areaSqM = 0;
            Parameter? areaParam = floor.get_Parameter(BuiltInParameter.HOST_AREA_COMPUTED);
            if (areaParam != null) areaSqM = RevitCompat.SqFeetToSqMeters(areaParam.AsDouble());

            return new
            {
                id = floor.Id.GetIdValue(),
                floorType = floorType.Name,
                levelName = level.Name,
                structural,
                heightOffsetMm = offsetMm,
                areaSqM
            };
        }

        private static object CreateColumn(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            JArray specs = ctx.Params["columns"] as JArray ?? new JArray(ctx.Params);
            bool isStructural = ctx.Params["structural"]?.Value<bool>() ?? true;

            BuiltInCategory cat = isStructural ? BuiltInCategory.OST_StructuralColumns : BuiltInCategory.OST_Columns;
            var created = new List<object>();

            using (var tx = new Transaction(doc, "Revit MCP: Create Column"))
            {
                tx.Start();
                foreach (JObject spec in specs.OfType<JObject>())
                {
                    XYZ pt = RevitCompat.ParsePointMm(spec["point"] ?? spec["location"]);
                    string? baseLevelName = spec["baseLevelName"]?.Value<string>() ?? spec["levelName"]?.Value<string>() ?? ctx.Params["levelName"]?.Value<string>();
                    string? topLevelName = spec["topLevelName"]?.Value<string>() ?? ctx.Params["topLevelName"]?.Value<string>();
                    string? familyName = spec["familyName"]?.Value<string>() ?? ctx.Params["familyName"]?.Value<string>();
                    string? typeName = spec["typeName"]?.Value<string>() ?? ctx.Params["typeName"]?.Value<string>();
                    double rotationDeg = spec["rotationDegrees"]?.Value<double>() ?? 0.0;

                    Level baseLevel = RevitCompat.FindLevel(doc, baseLevelName)
                        ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Base level not found.");

                    FamilySymbol symbol = RevitCompat.FindFamilySymbol(doc, cat, familyName, typeName)
                        ?? RevitCompat.FindFamilySymbol(doc, isStructural ? BuiltInCategory.OST_Columns : BuiltInCategory.OST_StructuralColumns, familyName, typeName)
                        ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "No matching column FamilySymbol loaded in document.");

                    if (!symbol.IsActive) symbol.Activate();

                    XYZ placePt = new XYZ(pt.X, pt.Y, baseLevel.Elevation);
                    StructuralType st = symbol.Category.Id.GetIdValue() == (long)BuiltInCategory.OST_StructuralColumns
                        ? StructuralType.Column
                        : StructuralType.NonStructural;

                    FamilyInstance col = doc.Create.NewFamilyInstance(placePt, symbol, baseLevel, st);

                    if (!string.IsNullOrWhiteSpace(topLevelName))
                    {
                        Level? topLevel = RevitCompat.FindLevel(doc, topLevelName);
                        if (topLevel != null)
                        {
                            Parameter? topParam = col.get_Parameter(BuiltInParameter.FAMILY_TOP_LEVEL_PARAM);
                            if (topParam != null && !topParam.IsReadOnly) topParam.Set(topLevel.Id);
                        }
                    }

                    if (Math.Abs(rotationDeg) > 1e-6)
                    {
                        Line axis = Line.CreateBound(placePt, placePt + XYZ.BasisZ);
                        ElementTransformUtils.RotateElement(doc, col.Id, axis, RevitCompat.DegreesToRadians(rotationDeg));
                    }

                    created.Add(new
                    {
                        id = col.Id.GetIdValue(),
                        familyName = symbol.FamilyName,
                        typeName = symbol.Name,
                        baseLevel = baseLevel.Name,
                        point = RevitCompat.SerializePointMm(placePt)
                    });
                }
                tx.Commit();
            }

            return new { count = created.Count, columns = created };
        }

        private static object CreateBeam(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            JArray specs = ctx.Params["beams"] as JArray ?? new JArray(ctx.Params);
            var created = new List<object>();

            using (var tx = new Transaction(doc, "Revit MCP: Create Beam"))
            {
                tx.Start();
                foreach (JObject spec in specs.OfType<JObject>())
                {
                    XYZ start = RevitCompat.ParsePointMm(spec["start"]);
                    XYZ end = RevitCompat.ParsePointMm(spec["end"]);
                    string? levelName = spec["levelName"]?.Value<string>() ?? ctx.Params["levelName"]?.Value<string>();
                    string? familyName = spec["familyName"]?.Value<string>() ?? ctx.Params["familyName"]?.Value<string>();
                    string? typeName = spec["typeName"]?.Value<string>() ?? ctx.Params["typeName"]?.Value<string>();

                    Level level = RevitCompat.FindLevel(doc, levelName)
                        ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Target level not found.");

                    FamilySymbol symbol = RevitCompat.FindFamilySymbol(doc, BuiltInCategory.OST_StructuralFraming, familyName, typeName)
                        ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "No Structural Framing (Beam) FamilySymbol loaded in document.");

                    if (!symbol.IsActive) symbol.Activate();

                    XYZ p0 = spec["start"]?["z"] != null ? start : new XYZ(start.X, start.Y, level.Elevation);
                    XYZ p1 = spec["end"]?["z"] != null ? end : new XYZ(end.X, end.Y, level.Elevation);
                    Line beamLine = Line.CreateBound(p0, p1);

                    FamilyInstance beam = doc.Create.NewFamilyInstance(beamLine, symbol, level, StructuralType.Beam);

                    created.Add(new
                    {
                        id = beam.Id.GetIdValue(),
                        familyName = symbol.FamilyName,
                        typeName = symbol.Name,
                        levelName = level.Name,
                        lengthMm = RevitCompat.FeetToMm(beamLine.Length)
                    });
                }
                tx.Commit();
            }

            return new { count = created.Count, beams = created };
        }

        private static object PlaceHostedFamily(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            long hostId = ctx.Params["hostElementId"]?.Value<long>()
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Missing 'hostElementId' (e.g., Wall ID).");

            Element host = doc.GetElement(RevitCompat.ToElementId(hostId))
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, $"Host element {hostId} not found.");

            XYZ location = RevitCompat.ParsePointMm(ctx.Params["point"] ?? ctx.Params["location"]);
            string? categoryStr = ctx.Params["category"]?.Value<string>();
            string? familyName = ctx.Params["familyName"]?.Value<string>();
            string? typeName = ctx.Params["typeName"]?.Value<string>();
            long? typeId = ctx.Params["typeId"]?.Value<long?>();
            double? sillHeightMm = ctx.Params["sillHeightMm"]?.Value<double?>();
            bool flipFacing = ctx.Params["flipFacing"]?.Value<bool>() ?? false;
            bool flipHand = ctx.Params["flipHand"]?.Value<bool>() ?? false;

            BuiltInCategory? bic = null;
            if (!string.IsNullOrWhiteSpace(categoryStr) && RevitCompat.TryResolveBuiltInCategory(doc, categoryStr, out BuiltInCategory parsed))
            {
                bic = parsed;
            }

            FamilySymbol symbol = RevitCompat.FindFamilySymbol(doc, bic, familyName, typeName, typeId)
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Matching hosted FamilySymbol not found.");

            Level level = RevitCompat.FindLevel(doc, ctx.Params["levelName"]?.Value<string>(), host.LevelId.GetIdValue() >= 0 ? host.LevelId.GetIdValue() : (long?)null)
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Level not found.");

            FamilyInstance instance;
            using (var tx = new Transaction(doc, "Revit MCP: Place Hosted Family"))
            {
                tx.Start();
                if (!symbol.IsActive) symbol.Activate();

                XYZ placePt = new XYZ(location.X, location.Y, level.Elevation + (sillHeightMm.HasValue ? RevitCompat.MmToFeet(sillHeightMm.Value) : location.Z));
                instance = doc.Create.NewFamilyInstance(placePt, symbol, host, level, StructuralType.NonStructural);

                if (sillHeightMm.HasValue)
                {
                    Parameter? sillParam = instance.get_Parameter(BuiltInParameter.INSTANCE_SILL_HEIGHT_PARAM);
                    if (sillParam != null && !sillParam.IsReadOnly)
                    {
                        sillParam.Set(RevitCompat.MmToFeet(sillHeightMm.Value));
                    }
                }

                if (flipFacing && instance.CanFlipFacing) instance.flipFacing();
                if (flipHand && instance.CanFlipHand) instance.flipHand();

                tx.Commit();
            }

            return new
            {
                id = instance.Id.GetIdValue(),
                familyName = symbol.FamilyName,
                typeName = symbol.Name,
                category = symbol.Category?.Name,
                hostElementId = hostId,
                levelName = level.Name
            };
        }

        private static object PlaceFamilyInstance(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            XYZ location = RevitCompat.ParsePointMm(ctx.Params["point"] ?? ctx.Params["location"]);
            string? categoryStr = ctx.Params["category"]?.Value<string>();
            string? familyName = ctx.Params["familyName"]?.Value<string>();
            string? typeName = ctx.Params["typeName"]?.Value<string>();
            long? typeId = ctx.Params["typeId"]?.Value<long?>();
            double rotationDeg = ctx.Params["rotationDegrees"]?.Value<double>() ?? 0.0;

            BuiltInCategory? bic = null;
            if (!string.IsNullOrWhiteSpace(categoryStr) && RevitCompat.TryResolveBuiltInCategory(doc, categoryStr, out BuiltInCategory parsed))
            {
                bic = parsed;
            }

            FamilySymbol symbol = RevitCompat.FindFamilySymbol(doc, bic, familyName, typeName, typeId)
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Matching FamilySymbol not found. Call revit_list_family_types first.");

            Level level = RevitCompat.FindLevel(doc, ctx.Params["levelName"]?.Value<string>(), ctx.Params["levelId"]?.Value<long?>())
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Target level not found.");

            FamilyInstance instance;
            using (var tx = new Transaction(doc, "Revit MCP: Place Family Instance"))
            {
                tx.Start();
                if (!symbol.IsActive) symbol.Activate();

                XYZ placePt = new XYZ(location.X, location.Y, level.Elevation + location.Z);
                instance = doc.Create.NewFamilyInstance(placePt, symbol, level, StructuralType.NonStructural);

                if (Math.Abs(rotationDeg) > 1e-6)
                {
                    Line axis = Line.CreateBound(placePt, placePt + XYZ.BasisZ);
                    ElementTransformUtils.RotateElement(doc, instance.Id, axis, RevitCompat.DegreesToRadians(rotationDeg));
                }

                tx.Commit();
            }

            return new
            {
                id = instance.Id.GetIdValue(),
                familyName = symbol.FamilyName,
                typeName = symbol.Name,
                category = symbol.Category?.Name,
                levelName = level.Name,
                rotationDegrees = rotationDeg
            };
        }

        private static object CreateRoom(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            XYZ pt = RevitCompat.ParsePointMm(ctx.Params["point"] ?? ctx.Params["location"]);
            Level level = RevitCompat.FindLevel(doc, ctx.Params["levelName"]?.Value<string>(), ctx.Params["levelId"]?.Value<long?>())
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Target level not found.");

            string? roomName = ctx.Params["name"]?.Value<string>();
            string? roomNumber = ctx.Params["number"]?.Value<string>();

            Room room;
            using (var tx = new Transaction(doc, "Revit MCP: Create Room"))
            {
                tx.Start();
                room = doc.Create.NewRoom(level, new UV(pt.X, pt.Y));
                if (!string.IsNullOrWhiteSpace(roomName))
                {
                    Parameter? pName = room.get_Parameter(BuiltInParameter.ROOM_NAME);
                    if (pName != null && !pName.IsReadOnly) pName.Set(roomName);
                }
                if (!string.IsNullOrWhiteSpace(roomNumber))
                {
                    room.Number = roomNumber;
                }
                tx.Commit();
            }

            return new
            {
                id = room.Id.GetIdValue(),
                name = room.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? room.Name,
                number = room.Number,
                levelName = level.Name,
                areaSqM = RevitCompat.SqFeetToSqMeters(room.Area)
            };
        }

        private static object CreateModelLines(CommandContext ctx)
        {
            Document doc = ctx.RequireDocument();
            JArray segments = ctx.Params["segments"] as JArray
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Missing 'segments' array of { start, end } in mm.");

            double elevationMm = ctx.Params["elevationMm"]?.Value<double>() ?? 0.0;
            if (!string.IsNullOrWhiteSpace(ctx.Params["levelName"]?.Value<string>()))
            {
                Level? lvl = RevitCompat.FindLevel(doc, ctx.Params["levelName"]?.Value<string>());
                if (lvl != null) elevationMm = RevitCompat.FeetToMm(lvl.Elevation);
            }

            double zFeet = RevitCompat.MmToFeet(elevationMm);
            var createdIds = new List<long>();

            using (var tx = new Transaction(doc, "Revit MCP: Create Model Lines"))
            {
                tx.Start();
                Plane plane = Plane.CreateByNormalAndOrigin(XYZ.BasisZ, new XYZ(0, 0, zFeet));
                SketchPlane sketchPlane = SketchPlane.Create(doc, plane);

                foreach (JObject seg in segments.OfType<JObject>())
                {
                    XYZ p0 = RevitCompat.ParsePointMm(seg["start"], elevationMm);
                    XYZ p1 = RevitCompat.ParsePointMm(seg["end"], elevationMm);
                    Line line = Line.CreateBound(new XYZ(p0.X, p0.Y, zFeet), new XYZ(p1.X, p1.Y, zFeet));
                    ModelCurve mc = doc.Create.NewModelCurve(line, sketchPlane);
                    createdIds.Add(mc.Id.GetIdValue());
                }

                tx.Commit();
            }

            return new { count = createdIds.Count, elementIds = createdIds, elevationMm };
        }

        private static WallType ResolveWallType(List<WallType> wallTypes, string? name)
        {
            if (!string.IsNullOrWhiteSpace(name))
            {
                var exact = wallTypes.FirstOrDefault(wt => string.Equals(wt.Name, name, StringComparison.OrdinalIgnoreCase));
                if (exact != null) return exact;

                var partial = wallTypes.FirstOrDefault(wt => wt.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);
                if (partial != null) return partial;
            }

            return wallTypes.FirstOrDefault(wt => wt.Kind == WallKind.Basic) ?? wallTypes.First();
        }
    }
}

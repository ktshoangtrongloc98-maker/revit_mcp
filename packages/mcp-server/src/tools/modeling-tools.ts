import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { RevitBridgeClient } from "../bridge/revit-client.js";
import { PointMmSchema, runBridgeTool } from "./helpers.js";

export function registerModelingTools(server: McpServer, client: RevitBridgeClient): void {
  server.tool(
    "revit_create_level",
    "Create a new Level at a specified elevation in millimeters (mm), optionally creating its associated Floor Plan view.",
    {
      elevationMm: z.number().describe("Level elevation in millimeters (mm)"),
      name: z.string().optional().describe("Level name (e.g., 'Tang 2', 'Level 2')"),
      createFloorPlan: z.boolean().optional().describe("Automatically create a Floor Plan view for this level (default true)")
    },
    async (args) => runBridgeTool(client, "create_level", args)
  );

  server.tool(
    "revit_create_grid",
    "Create one or more straight or curved Grid lines in Revit (coordinates in mm).",
    {
      grids: z
        .array(
          z.object({
            start: PointMmSchema.describe("Start point (mm)"),
            end: PointMmSchema.describe("End point (mm)"),
            midPoint: PointMmSchema.optional().describe("Optional midpoint (mm) to create an arc grid"),
            name: z.string().optional().describe("Grid bubble label (e.g., 'A', 'B', '1', '2')")
          })
        )
        .min(1)
        .describe("List of grid specifications")
    },
    async (args) => runBridgeTool(client, "create_grid", args)
  );

  server.tool(
    "revit_create_wall",
    "Create one or more straight or arc Walls in a single undoable Transaction (coordinates and height in mm).",
    {
      levelName: z.string().optional().describe("Default level name for all walls in this batch"),
      wallTypeName: z.string().optional().describe("Default WallType name (exact or partial match)"),
      walls: z
        .array(
          z.object({
            start: PointMmSchema.describe("Wall start point (mm)"),
            end: PointMmSchema.describe("Wall end point (mm)"),
            midPoint: PointMmSchema.optional().describe("Optional midpoint (mm) to create a curved arc wall"),
            heightMm: z.number().positive().optional().describe("Unconnected height in mm (default 3000)"),
            baseOffsetMm: z.number().optional().describe("Base offset from level in mm (default 0)"),
            levelName: z.string().optional().describe("Override level name for this wall"),
            wallTypeName: z.string().optional().describe("Override WallType name for this wall"),
            structural: z.boolean().optional().describe("Mark as structural wall (default false)"),
            flip: z.boolean().optional().describe("Flip wall orientation (default false)")
          })
        )
        .min(1)
        .describe("List of wall segments to create")
    },
    async (args) => runBridgeTool(client, "create_wall", args)
  );

  server.tool(
    "revit_create_floor",
    "Create a Floor slab from a closed polygon boundary (array of 3+ XY points in mm).",
    {
      boundaryPoints: z.array(PointMmSchema).min(3).describe("Ordered polygon vertices in mm (automatically closed)"),
      levelName: z.string().optional().describe("Target level name"),
      levelId: z.number().int().optional().describe("Target level ID"),
      floorTypeName: z.string().optional().describe("FloorType name (exact or partial match)"),
      structural: z.boolean().optional().describe("Mark as structural slab (default false)"),
      heightOffsetMm: z.number().optional().describe("Height offset from level in mm (default 0)")
    },
    async (args) => runBridgeTool(client, "create_floor", args)
  );

  server.tool(
    "revit_create_column",
    "Place one or more structural or architectural Columns at XY locations (mm).",
    {
      levelName: z.string().optional().describe("Default base level name"),
      topLevelName: z.string().optional().describe("Default top level name"),
      familyName: z.string().optional().describe("Default column family name"),
      typeName: z.string().optional().describe("Default column type name"),
      structural: z.boolean().optional().describe("Place as structural column (default true)"),
      columns: z
        .array(
          z.object({
            point: PointMmSchema.describe("Column placement XY coordinate (mm)"),
            baseLevelName: z.string().optional(),
            topLevelName: z.string().optional(),
            familyName: z.string().optional(),
            typeName: z.string().optional(),
            rotationDegrees: z.number().optional().describe("Rotation around Z axis in degrees")
          })
        )
        .min(1)
    },
    async (args) => runBridgeTool(client, "create_column", args)
  );

  server.tool(
    "revit_create_beam",
    "Create one or more structural framing Beams between start and end points (mm).",
    {
      levelName: z.string().optional().describe("Default reference level name"),
      familyName: z.string().optional().describe("Default beam family name"),
      typeName: z.string().optional().describe("Default beam type name"),
      beams: z
        .array(
          z.object({
            start: PointMmSchema.describe("Beam start point (mm)"),
            end: PointMmSchema.describe("Beam end point (mm)"),
            levelName: z.string().optional(),
            familyName: z.string().optional(),
            typeName: z.string().optional()
          })
        )
        .min(1)
    },
    async (args) => runBridgeTool(client, "create_beam", args)
  );

  server.tool(
    "revit_place_hosted_family",
    "Place a Door, Window, or other host-based Family Instance onto a host element (such as a Wall ID) at an XYZ point (mm).",
    {
      hostElementId: z.number().int().describe("Host element ID (e.g., Wall Element ID)"),
      point: PointMmSchema.describe("Insertion point on/near the host (mm)"),
      category: z.string().optional().describe("Category filter (e.g., 'Doors', 'Windows')"),
      familyName: z.string().optional().describe("Family name"),
      typeName: z.string().optional().describe("Type name"),
      typeId: z.number().int().optional().describe("Exact FamilySymbol Element ID"),
      levelName: z.string().optional().describe("Optional level name"),
      sillHeightMm: z.number().optional().describe("Sill height in mm (for windows)"),
      flipFacing: z.boolean().optional().describe("Flip swing/facing direction"),
      flipHand: z.boolean().optional().describe("Flip hinge/hand direction")
    },
    async (args) => runBridgeTool(client, "place_hosted_family", args)
  );

  server.tool(
    "revit_place_family_instance",
    "Place a standalone Family Instance (furniture, equipment, plumbing/lighting fixtures, trees, etc.) at an XYZ point (mm).",
    {
      point: PointMmSchema.describe("Placement point (mm)"),
      category: z.string().optional().describe("Category filter (e.g., 'Furniture', 'PlumbingFixtures', 'LightingFixtures')"),
      familyName: z.string().optional().describe("Family name"),
      typeName: z.string().optional().describe("Type name"),
      typeId: z.number().int().optional().describe("Exact FamilySymbol Element ID"),
      levelName: z.string().optional().describe("Level name"),
      levelId: z.number().int().optional().describe("Level ID"),
      rotationDegrees: z.number().optional().describe("Rotation around Z axis in degrees (default 0)")
    },
    async (args) => runBridgeTool(client, "place_family_instance", args)
  );

  server.tool(
    "revit_create_room",
    "Place a Room inside an enclosed wall boundary on a specified level at an XY point (mm).",
    {
      point: PointMmSchema.describe("Interior XY point inside the enclosed room boundary (mm)"),
      levelName: z.string().optional().describe("Target level name"),
      levelId: z.number().int().optional().describe("Target level ID"),
      name: z.string().optional().describe("Room name (e.g., 'Phong khach', 'Bedroom 1')"),
      number: z.string().optional().describe("Room number (e.g., '101')")
    },
    async (args) => runBridgeTool(client, "create_room", args)
  );

  server.tool(
    "revit_create_model_lines",
    "Draw 3D Model Lines on a horizontal plane at a given level or elevation (mm).",
    {
      segments: z
        .array(
          z.object({
            start: PointMmSchema.describe("Line start point (mm)"),
            end: PointMmSchema.describe("Line end point (mm)")
          })
        )
        .min(1)
        .describe("Array of line segments"),
      levelName: z.string().optional().describe("Optional level whose elevation defines the sketch plane"),
      elevationMm: z.number().optional().describe("Elevation in mm if levelName is omitted (default 0)")
    },
    async (args) => runBridgeTool(client, "create_model_lines", args)
  );
}

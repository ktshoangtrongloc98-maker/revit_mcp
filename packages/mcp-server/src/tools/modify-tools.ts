import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { RevitBridgeClient } from "../bridge/revit-client.js";
import { PointMmSchema, runBridgeTool } from "./helpers.js";

export function registerModifyTools(server: McpServer, client: RevitBridgeClient): void {
  server.tool(
    "revit_move_elements",
    "Translate one or more Revit elements by a displacement vector (dxMm, dyMm, dzMm) in millimeters.",
    {
      elementIds: z.array(z.number().int()).min(1).describe("Element IDs to move"),
      dxMm: z.number().optional().describe("Delta X in mm (default 0)"),
      dyMm: z.number().optional().describe("Delta Y in mm (default 0)"),
      dzMm: z.number().optional().describe("Delta Z in mm (default 0)")
    },
    async (args) => runBridgeTool(client, "move_elements", args)
  );

  server.tool(
    "revit_rotate_elements",
    "Rotate one or more Revit elements around a vertical Z-axis at an origin point (mm) by angleDegrees (counter-clockwise).",
    {
      elementIds: z.array(z.number().int()).min(1).describe("Element IDs to rotate"),
      angleDegrees: z.number().describe("Rotation angle in degrees (positive = counter-clockwise)"),
      origin: PointMmSchema.optional().describe("Rotation axis center point in mm (defaults to first element's center)")
    },
    async (args) => runBridgeTool(client, "rotate_elements", args)
  );

  server.tool(
    "revit_copy_elements",
    "Copy (or linearly array) one or more Revit elements by a step vector (dxMm, dyMm, dzMm) repeated 'count' times.",
    {
      elementIds: z.array(z.number().int()).min(1).describe("Element IDs to copy"),
      dxMm: z.number().optional().describe("Step X in mm (default 0)"),
      dyMm: z.number().optional().describe("Step Y in mm (default 0)"),
      dzMm: z.number().optional().describe("Step Z in mm (default 0)"),
      count: z.number().int().min(1).max(100).optional().describe("Number of copies to create along the step vector (default 1)")
    },
    async (args) => runBridgeTool(client, "copy_elements", args)
  );

  server.tool(
    "revit_delete_elements",
    "Delete one or more Revit elements by ID in an undoable Transaction (may trigger a Revit confirmation dialog if Confirm Destructive Actions is enabled).",
    {
      elementIds: z.array(z.number().int()).min(1).describe("Element IDs to delete")
    },
    async (args) => runBridgeTool(client, "delete_elements", args)
  );
}

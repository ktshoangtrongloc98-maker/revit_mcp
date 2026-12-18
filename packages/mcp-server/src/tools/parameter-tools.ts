import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { RevitBridgeClient } from "../bridge/revit-client.js";
import { runBridgeTool } from "./helpers.js";

export function registerParameterTools(server: McpServer, client: RevitBridgeClient): void {
  server.tool(
    "revit_get_parameters",
    "Read instance and type parameters of a Revit element (lengths returned in mm, areas in m2, angles in degrees).",
    {
      elementId: z.number().int().describe("Target Revit Element ID"),
      parameterNames: z.array(z.string()).optional().describe("Optional list of parameter names to filter"),
      includeTypeParameters: z.boolean().optional().describe("Include type parameters (default true)")
    },
    async (args) => runBridgeTool(client, "get_parameters", args)
  );

  server.tool(
    "revit_set_parameters",
    "Batch update one or more parameters across Revit elements in a single undoable Transaction. Length values are in mm, angles in degrees.",
    {
      updates: z
        .array(
          z.object({
            elementId: z.number().int().describe("Element ID"),
            parameterName: z.string().describe("Parameter name"),
            value: z.union([z.string(), z.number(), z.boolean()]).describe("New value (mm for length, degrees for angle, m2 for area)"),
            isTypeParameter: z.boolean().optional().describe("Set true to explicitly edit the element's Type parameter")
          })
        )
        .min(1)
        .describe("List of parameter updates"),
      transactionName: z.string().optional().describe("Custom Revit Undo transaction name")
    },
    async (args) => runBridgeTool(client, "set_parameters", args)
  );

  server.tool(
    "revit_list_schedules",
    "List all Revit Schedules (ViewSchedule) with row and column counts.",
    {},
    async () => runBridgeTool(client, "list_schedules")
  );

  server.tool(
    "revit_get_schedule_data",
    "Extract tabular headers and rows from a Revit Schedule for BOM, quantity takeoff, or QA analysis.",
    {
      scheduleId: z.number().int().optional().describe("Schedule Element ID"),
      scheduleName: z.string().optional().describe("Schedule name (exact or partial match)"),
      maxRows: z.number().int().min(1).max(5000).optional().describe("Maximum rows to return (default 500)")
    },
    async (args) => runBridgeTool(client, "get_schedule_data", args)
  );

  server.tool(
    "revit_list_rooms",
    "List all Rooms in the project with number, name, level, area (m2), perimeter (mm), volume (m3), and placement status.",
    {
      levelName: z.string().optional().describe("Optional filter by level name")
    },
    async (args) => runBridgeTool(client, "list_rooms", args)
  );

  server.tool(
    "revit_get_warnings",
    "Audit active Revit model warnings grouped by warning message with counts and sample failing Element IDs.",
    {
      limit: z.number().int().min(1).max(1000).optional().describe("Max unique warning groups to return (default 200)")
    },
    async (args) => runBridgeTool(client, "get_warnings", args)
  );
}

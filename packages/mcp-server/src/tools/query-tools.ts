import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { RevitBridgeClient } from "../bridge/revit-client.js";
import { runBridgeTool } from "./helpers.js";

export function registerQueryTools(server: McpServer, client: RevitBridgeClient): void {
  server.tool(
    "revit_ping",
    "Check live connection to Autodesk Revit, Revit version (e.g. 2026), active document, and bridge security flags.",
    {},
    async () => runBridgeTool(client, "ping")
  );

  server.tool(
    "revit_get_document_info",
    "Get active Revit document metadata: title, project info, display units, active view (including View Range in mm for plan views), and element counts.",
    {},
    async () => runBridgeTool(client, "get_document_info")
  );

  server.tool(
    "revit_list_levels",
    "List all Levels in the active Revit document ordered by elevation (mm).",
    {},
    async () => runBridgeTool(client, "list_levels")
  );

  server.tool(
    "revit_list_grids",
    "List all Grid lines in the active Revit document with start/end coordinates in mm.",
    {},
    async () => runBridgeTool(client, "list_grids")
  );

  server.tool(
    "revit_list_categories",
    "List Revit categories in the active document with their element instance counts.",
    {
      includeEmpty: z.boolean().optional().describe("Include categories with 0 instances (default false)")
    },
    async (args) => runBridgeTool(client, "list_categories", args)
  );

  server.tool(
    "revit_list_family_types",
    "List loaded Family & Type symbols in the Revit project. Call this before placing walls, floors, columns, beams, doors, windows, or furniture to discover exact type names.",
    {
      category: z.string().optional().describe("Category name or BuiltInCategory (e.g., 'Walls', 'Floors', 'Doors', 'Windows', 'StructuralColumns', 'StructuralFraming', 'Furniture')"),
      search: z.string().optional().describe("Case-insensitive substring filter on family or type name"),
      limit: z.number().int().min(1).max(1000).optional().describe("Max number of types to return (default 200)")
    },
    async (args) => runBridgeTool(client, "list_family_types", args)
  );

  server.tool(
    "revit_query_elements",
    "Search and filter model elements by category, family, type, level, view, or parameter value.",
    {
      category: z.string().optional().describe("Category name (e.g., 'Walls', 'Floors', 'Doors', 'Rooms', 'Ramps', 'StructuralColumns')"),
      familyName: z.string().optional().describe("Substring filter on family name"),
      typeName: z.string().optional().describe("Substring filter on type name"),
      levelName: z.string().optional().describe("Substring filter on level name"),
      viewId: z.number().int().optional().describe("Restrict search to elements visible in this View ID"),
      activeViewOnly: z.boolean().optional().describe("If true, only search elements visible in the active view"),
      parameterFilter: z
        .object({
          name: z.string().describe("Parameter name"),
          operator: z.enum(["equals", "not_equals", "contains", "gt", "gte", "lt", "lte"]).optional().describe("Comparison operator (default 'equals')"),
          value: z.union([z.string(), z.number(), z.boolean()]).describe("Expected value (lengths in mm)")
        })
        .optional()
        .describe("Optional parameter filter condition"),
      limit: z.number().int().min(1).max(1000).optional().describe("Maximum elements to return (default 100)")
    },
    async (args) => runBridgeTool(client, "query_elements", args)
  );

  server.tool(
    "revit_get_element_details",
    "Inspect full details of one or more Revit elements by ID, including location (mm), bounding box (mm), and all instance & type parameters.",
    {
      elementIds: z.array(z.number().int()).min(1).describe("Array of Revit Element IDs to inspect"),
      includeTypeParameters: z.boolean().optional().describe("Include Type parameters (default true)")
    },
    async (args) => runBridgeTool(client, "get_element_details", args)
  );

  server.tool(
    "revit_get_selected_elements",
    "Get the elements currently selected by the user in the Revit UI.",
    {},
    async () => runBridgeTool(client, "get_selected_elements")
  );

  server.tool(
    "revit_select_elements",
    "Select elements in the Revit UI and optionally zoom to fit them.",
    {
      elementIds: z.array(z.number().int()).min(1).describe("Element IDs to select"),
      zoomToFit: z.boolean().optional().describe("Zoom Revit active view to show selected elements (default false)")
    },
    async (args) => runBridgeTool(client, "select_elements", args)
  );
}

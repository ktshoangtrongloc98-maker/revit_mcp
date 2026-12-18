import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { RevitBridgeClient } from "../bridge/revit-client.js";
import { errResult, PointMmSchema, runBridgeTool } from "./helpers.js";

interface ExportViewImageResult {
  viewId: number;
  viewName: string;
  filePath: string;
  fileSizeBytes: number;
  mimeType: string;
  base64?: string | null;
}

export function registerViewSheetTools(server: McpServer, client: RevitBridgeClient): void {
  server.tool(
    "revit_list_views",
    "List Views in the document (Floor Plans, Ceiling Plans, Sections, Elevations, 3D Views, Drafting Views) including scale and View Range (mm) for Plan Views.",
    {
      viewType: z.string().optional().describe("Optional filter by ViewType (e.g., 'FloorPlan', 'CeilingPlan', 'ThreeD', 'Section', 'Elevation', 'DraftingView')"),
      includeTemplates: z.boolean().optional().describe("Include View Templates (default false)")
    },
    async (args) => runBridgeTool(client, "list_views", args)
  );

  server.tool(
    "revit_create_view",
    "Create a new FloorPlan, CeilingPlan, 3D, or Section view in Revit.",
    {
      kind: z.enum(["FloorPlan", "CeilingPlan", "3D", "Section"]).describe("Type of view to create"),
      name: z.string().optional().describe("View name"),
      scale: z.number().int().positive().optional().describe("View scale denominator (e.g., 100 for 1:100, 50 for 1:50)"),
      levelName: z.string().optional().describe("Level name (for FloorPlan / CeilingPlan)"),
      levelId: z.number().int().optional().describe("Level ID (for FloorPlan / CeilingPlan)"),
      start: PointMmSchema.optional().describe("Section line start point in mm (required when kind='Section')"),
      end: PointMmSchema.optional().describe("Section line end point in mm (required when kind='Section')"),
      depthMm: z.number().positive().optional().describe("Section far clip depth in mm (default 5000)"),
      minZMm: z.number().optional().describe("Section bottom Z in mm (default -1000)"),
      maxZMm: z.number().optional().describe("Section top Z in mm (default 10000)")
    },
    async (args) => runBridgeTool(client, "create_view", args)
  );

  server.tool(
    "revit_list_sheets",
    "List all Drawing Sheets (ViewSheet) with sheet number, sheet name, and placed viewports.",
    {},
    async () => runBridgeTool(client, "list_sheets")
  );

  server.tool(
    "revit_create_sheet",
    "Create a new Drawing Sheet (ViewSheet) with a specified sheet number, name, and optional titleblock.",
    {
      sheetNumber: z.string().describe("Unique sheet number (e.g., 'A101', 'KT-01')"),
      sheetName: z.string().describe("Sheet title (e.g., 'MAT BANG TANG 1')"),
      titleBlockName: z.string().optional().describe("Optional Title Block family or type name (e.g., 'A3_LDC- HTL_KTTC')")
    },
    async (args) => runBridgeTool(client, "create_sheet", args)
  );

  server.tool(
    "revit_place_viewport",
    "Place a View onto a Drawing Sheet at paper coordinates (x, y) in millimeters.",
    {
      sheetId: z.number().int().describe("Target ViewSheet Element ID"),
      viewId: z.number().int().describe("View Element ID to place on the sheet"),
      point: PointMmSchema.optional().describe("Viewport center in sheet paper mm (default { x: 200, y: 150 })")
    },
    async (args) => runBridgeTool(client, "place_viewport", args)
  );

  server.tool(
    "revit_create_annotation",
    "Create 2D drafting annotations in a view: 'text_note', 'detail_line', 'tag' (category tag on targetElementId), or 'dimension' (linear dimension across grids/lines).",
    {
      kind: z.enum(["text_note", "detail_line", "tag", "dimension"]).describe("Annotation kind"),
      viewId: z.number().int().optional().describe("Target view ID (defaults to active view)"),
      text: z.string().optional().describe("Text content (required for 'text_note')"),
      point: PointMmSchema.optional().describe("Placement point in mm (for 'text_note' or optional tag head position)"),
      start: PointMmSchema.optional().describe("Start point in mm (for 'detail_line' or 'dimension' line)"),
      end: PointMmSchema.optional().describe("End point in mm (for 'detail_line' or 'dimension' line)"),
      targetElementId: z.number().int().optional().describe("Element ID to tag (required for 'tag')"),
      addLeader: z.boolean().optional().describe("Add leader line to tag (default true)"),
      referenceElementIds: z.array(z.number().int()).optional().describe("2+ Grid or Line Element IDs to dimension (required for 'dimension')")
    },
    async (args) => runBridgeTool(client, "create_annotation", args)
  );

  server.tool(
    "revit_override_graphics",
    "Override element graphics in a view: apply RGB solid fill/line color, transparency, halftone, hide, unhide, isolate temporarily, or reset overrides.",
    {
      action: z
        .enum(["color", "hide", "unhide", "isolate", "reset", "reset_temporary"])
        .describe("Graphic override action"),
      elementIds: z.array(z.number().int()).optional().describe("Target Element IDs (not needed for 'reset_temporary')"),
      viewId: z.number().int().optional().describe("Target view ID (defaults to active view)"),
      colorRgb: z
        .tuple([z.number().int().min(0).max(255), z.number().int().min(0).max(255), z.number().int().min(0).max(255)])
        .optional()
        .describe("RGB color array [R, G, B] (0-255) for action='color'"),
      transparency: z.number().int().min(0).max(100).optional().describe("Surface transparency 0-100"),
      halftone: z.boolean().optional().describe("Display elements in halftone")
    },
    async (args) => runBridgeTool(client, "override_graphics", args)
  );

  server.tool(
    "revit_export_view_image",
    "Export a Revit View to PNG and return both metadata and the rendered image so multimodal AI (Antigravity, Claude, ChatGPT) can visually inspect the Revit model.",
    {
      viewId: z.number().int().optional().describe("View ID to export (defaults to active view)"),
      pixelSize: z.number().int().min(256).max(4096).optional().describe("Image width/height in pixels (default 1280)"),
      includeBase64: z.boolean().optional().describe("Return image content block directly to AI (default true)")
    },
    async (args) => {
      try {
        const res = await client.call<ExportViewImageResult>("export_view_image", args);
        const content: Array<
          | { type: "text"; text: string }
          | { type: "image"; data: string; mimeType: string }
        > = [
          {
            type: "text",
            text: JSON.stringify(
              {
                viewId: res.viewId,
                viewName: res.viewName,
                filePath: res.filePath,
                fileSizeBytes: res.fileSizeBytes
              },
              null,
              2
            )
          }
        ];

        if (res.base64) {
          content.push({
            type: "image",
            data: res.base64,
            mimeType: res.mimeType || "image/png"
          });
        }

        return { content };
      } catch (err) {
        return errResult(err);
      }
    }
  );
}

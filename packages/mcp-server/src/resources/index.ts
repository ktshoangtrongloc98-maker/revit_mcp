import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { RevitBridgeClient } from "../bridge/revit-client.js";

export function registerResourcesAndPrompts(server: McpServer, client: RevitBridgeClient): void {
  // --- Live MCP Resources ---

  server.resource(
    "revit-document-summary",
    "revit://document/summary",
    {
      description: "Live overview of the currently open Autodesk Revit document, project info, active view, View Range, and counts.",
      mimeType: "application/json"
    },
    async (uri) => {
      const data = await client.call("get_document_info");
      return {
        contents: [
          {
            uri: uri.href,
            mimeType: "application/json",
            text: JSON.stringify(data, null, 2)
          }
        ]
      };
    }
  );

  server.resource(
    "revit-document-levels",
    "revit://document/levels",
    {
      description: "Live list of all Levels and elevations (mm) in the active Revit model.",
      mimeType: "application/json"
    },
    async (uri) => {
      const data = await client.call("list_levels");
      return {
        contents: [
          {
            uri: uri.href,
            mimeType: "application/json",
            text: JSON.stringify(data, null, 2)
          }
        ]
      };
    }
  );

  server.resource(
    "revit-document-views",
    "revit://document/views",
    {
      description: "Live list of all Views (including View Range in mm for plan views) in the active Revit model.",
      mimeType: "application/json"
    },
    async (uri) => {
      const data = await client.call("list_views");
      return {
        contents: [
          {
            uri: uri.href,
            mimeType: "application/json",
            text: JSON.stringify(data, null, 2)
          }
        ]
      };
    }
  );

  server.resource(
    "revit-document-warnings",
    "revit://document/warnings",
    {
      description: "Live grouped model warnings in the active Revit document.",
      mimeType: "application/json"
    },
    async (uri) => {
      const data = await client.call("get_warnings");
      return {
        contents: [
          {
            uri: uri.href,
            mimeType: "application/json",
            text: JSON.stringify(data, null, 2)
          }
        ]
      };
    }
  );

  // --- Reusable MCP Prompts ---

  server.prompt(
    "revit-model-audit",
    "Run a structured BIM QA/QC audit of the active Revit project (levels, rooms, warnings, unplaced views/sheets).",
    {},
    () => ({
      messages: [
        {
          role: "user",
          content: {
            type: "text",
            text:
              "Hãy kiểm tra tổng thể mô hình Revit đang mở bằng các công cụ MCP:\n" +
              "1. Gọi `revit_get_document_info`, `revit_list_levels`, `revit_list_rooms`, `revit_get_warnings`, và `revit_list_sheets`.\n" +
              "2. Tóm tắt tình trạng dự án (số tầng, tổng diện tích sàn/phòng, số bản vẽ, top cảnh báo nghiêm trọng nhất).\n" +
              "3. Đề xuất các bước xử lý ưu tiên và hỏi tôi có muốn highlight các đối tượng lỗi bằng `revit_override_graphics` hay không."
          }
        }
      ]
    })
  );

  server.prompt(
    "revit-create-simple-building",
    "Guided workflow to draw grids, levels, columns, walls, floor slab, doors, windows, and rooms in Revit.",
    {
      widthMm: z.string().optional().describe("Building width in mm (e.g. '8000')"),
      depthMm: z.string().optional().describe("Building depth in mm (e.g. '12000')"),
      floors: z.string().optional().describe("Number of storeys (e.g. '2')")
    },
    (args) => ({
      messages: [
        {
          role: "user",
          content: {
            type: "text",
            text:
              `Hãy dựng mô hình khung nhà đơn giản kích thước ${args.widthMm ?? "8000"}mm x ${args.depthMm ?? "12000"}mm, ` +
              `số tầng: ${args.floors ?? "2"} trực tiếp trên Revit:\n` +
              "1. Kiểm tra `revit_list_levels` và `revit_list_family_types` cho Walls, Floors, StructuralColumns, Doors, Windows.\n" +
              "2. Tạo hệ trục Grid bằng `revit_create_grid` và các tầng còn thiếu bằng `revit_create_level`.\n" +
              "3. Tạo cột (`revit_create_column`), tường bao (`revit_create_wall`), sàn (`revit_create_floor`), cửa đi/cửa sổ (`revit_place_hosted_family`) và phòng (`revit_create_room`).\n" +
              "4. Xuất ảnh kiểm tra bằng `revit_export_view_image` để xác nhận kết quả."
          }
        }
      ]
    })
  );

  server.prompt(
    "revit-htl-tool-assistant",
    "Specialized Revit 2026 assistant for researching, testing, and extending HTL TOOL workflows (e.g., 3D sloped ramps, SlabShapeEditor, View Range 2D annotations).",
    {
      task: z.string().optional().describe("Specific HTL TOOL research or testing goal")
    },
    (args) => ({
      messages: [
        {
          role: "user",
          content: {
            type: "text",
            text:
              "Tôi đang nghiên cứu và nâng cấp bộ công cụ **HTL TOOL trên Autodesk Revit 2026**.\n" +
              (args.task ? `Mục tiêu hiện tại: ${args.task}\n` : "") +
              "Hãy sử dụng các công cụ `revit_ping`, `revit_get_document_info` (chú ý thông số `viewRange` của View Plan), " +
              "`revit_get_selected_elements`, `revit_get_element_details`, `revit_export_view_image`, và (khi cần thử nghiệm nhanh Revit 2026 API) `revit_execute_csharp` " +
              "để kiểm tra mô hình thực tế, phân tích hình học/tọa độ theo mm và hỗ trợ hoàn thiện tính năng cho HTL TOOL."
          }
        }
      ]
    })
  );
}

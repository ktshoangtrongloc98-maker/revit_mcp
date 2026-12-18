import net from "node:net";
import type { JsonRpcRequest, JsonRpcResponse } from "../src/bridge/types.js";

export type MockHandler = (
  method: string,
  params: Record<string, unknown>,
  req: JsonRpcRequest
) => unknown | Promise<unknown>;

export interface MockRevitServer {
  host: string;
  port: number;
  requests: JsonRpcRequest[];
  close: () => Promise<void>;
}

/**
 * Lightweight TCP NDJSON JSON-RPC 2.0 server simulating the C# Revit 2026 Add-in
 * for deterministic integration testing without needing Windows/Revit open.
 */
export async function startMockRevitServer(
  handler?: MockHandler,
  options: { authToken?: string } = {}
): Promise<MockRevitServer> {
  const requests: JsonRpcRequest[] = [];

  const defaultHandler: MockHandler = (method, params) => {
    switch (method) {
      case "ping":
        return {
          ok: true,
          bridge: "HTL TOOL - Revit MCP Bridge",
          revitVersionName: "Autodesk Revit 2026",
          revitVersionNumber: "2026",
          activeDocument: { title: "NhaPho_HTL.rvt" },
          security: { allowDynamicScripts: true, confirmDynamicScripts: false }
        };
      case "get_document_info":
        return {
          title: "NhaPho_HTL.rvt",
          activeView: {
            id: 101,
            name: "Level 1",
            viewType: "FloorPlan",
            viewRange: { cutPlaneOffsetMm: 1200, topClipOffsetMm: 2300, bottomClipOffsetMm: 0, viewDepthOffsetMm: 0 }
          },
          counts: { levels: 3, grids: 6, views: 12, sheets: 4, warnings: 2 }
        };
      case "list_levels":
        return {
          count: 2,
          levels: [
            { id: 1, name: "Tang 1", elevationMm: 0 },
            { id: 2, name: "Tang 2", elevationMm: 3600 }
          ]
        };
      case "list_views":
        return { count: 1, views: [{ id: 101, name: "Level 1", viewType: "FloorPlan", scale: 100 }] };
      case "get_warnings":
        return { totalWarnings: 0, uniqueTypes: 0, warnings: [] };
      case "create_wall":
        return {
          count: Array.isArray(params.walls) ? params.walls.length : 1,
          walls: [{ id: 5001, wallType: params.wallTypeName ?? "Generic - 200mm", levelName: params.levelName ?? "Tang 1", lengthMm: 5000, heightMm: 3000 }]
        };
      case "export_view_image":
        return {
          viewId: 101,
          viewName: "Level 1",
          filePath: "C:\\Temp\\view_101.png",
          fileSizeBytes: 68,
          mimeType: "image/png",
          base64: "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="
        };
      case "execute_csharp":
        return { ok: true, description: params.description, output: "HTL Ramp OK\n", result: { slopePercent: 12.5 } };
      default:
        return { ok: true, echoMethod: method, echoParams: params };
    }
  };

  const server = net.createServer((socket) => {
    socket.setEncoding("utf8");
    let buf = "";

    socket.on("data", async (chunk: string) => {
      buf += chunk;
      let idx = buf.indexOf("\n");
      while (idx !== -1) {
        const line = buf.slice(0, idx).trim();
        buf = buf.slice(idx + 1);
        idx = buf.indexOf("\n");
        if (!line) continue;

        let req: JsonRpcRequest;
        try {
          req = JSON.parse(line) as JsonRpcRequest;
        } catch {
          const errResp: JsonRpcResponse = {
            jsonrpc: "2.0",
            id: null,
            error: { code: -32700, message: "Parse error" }
          };
          socket.write(JSON.stringify(errResp) + "\n");
          continue;
        }

        requests.push(req);

        if (options.authToken && req.authToken !== options.authToken) {
          const unauth: JsonRpcResponse = {
            jsonrpc: "2.0",
            id: req.id,
            error: { code: -32002, message: "Invalid or missing bridge auth token." }
          };
          socket.write(JSON.stringify(unauth) + "\n");
          continue;
        }

        try {
          const fn = handler ?? defaultHandler;
          const result = await fn(req.method, req.params ?? {}, req);
          const okResp: JsonRpcResponse = { jsonrpc: "2.0", id: req.id, result };
          socket.write(JSON.stringify(okResp) + "\n");
        } catch (err) {
          const failResp: JsonRpcResponse = {
            jsonrpc: "2.0",
            id: req.id,
            error: { code: -32004, message: err instanceof Error ? err.message : String(err) }
          };
          socket.write(JSON.stringify(failResp) + "\n");
        }
      }
    });
  });

  await new Promise<void>((resolve, reject) => {
    server.listen(0, "127.0.0.1", () => resolve());
    server.on("error", reject);
  });

  const addr = server.address();
  if (!addr || typeof addr === "string") {
    throw new Error("Failed to bind mock Revit TCP server");
  }

  return {
    host: "127.0.0.1",
    port: addr.port,
    requests,
    close: async () => {
      await new Promise<void>((resolve) => server.close(() => resolve()));
    }
  };
}

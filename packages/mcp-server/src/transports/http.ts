import { randomUUID } from "node:crypto";
import type { Server } from "node:http";
import express, { type Request, type Response, type NextFunction } from "express";
import cors from "cors";
import { StreamableHTTPServerTransport } from "@modelcontextprotocol/sdk/server/streamableHttp.js";
import { isInitializeRequest } from "@modelcontextprotocol/sdk/types.js";
import { RevitBridgeClient } from "../bridge/revit-client.js";
import { createRevitMcpServer, SERVER_NAME, SERVER_VERSION } from "../server.js";

export interface HttpTransportOptions {
  host: string;
  port: number;
  authToken?: string;
}

export interface RunningHttpServer {
  httpServer: Server;
  url: string;
  close: () => Promise<void>;
}

/**
 * Starts the Streamable HTTP MCP server (/mcp) with Express + CORS + optional Bearer Auth.
 * Ideal for ChatGPT (Remote MCP / Connectors), remote Antigravity, and web/cloud AI agents.
 */
export async function startHttpTransport(
  client: RevitBridgeClient,
  options: HttpTransportOptions
): Promise<RunningHttpServer> {
  const app = express();
  app.use(cors({ origin: "*", exposedHeaders: ["Mcp-Session-Id"] }));
  app.use(express.json({ limit: "20mb" }));

  const sessions = new Map<string, StreamableHTTPServerTransport>();

  // Optional Bearer token guard for /mcp
  const authMiddleware = (req: Request, res: Response, next: NextFunction): void => {
    if (!options.authToken) {
      next();
      return;
    }

    const header = req.headers.authorization;
    const expected = `Bearer ${options.authToken}`;
    if (header !== expected) {
      res.status(401).json({
        jsonrpc: "2.0",
        error: { code: -32002, message: "Unauthorized: valid Bearer token required." },
        id: null
      });
      return;
    }
    next();
  };

  // Health endpoint (also probes Revit TCP bridge connectivity)
  app.get("/health", async (_req: Request, res: Response) => {
    let revitStatus: Record<string, unknown>;
    try {
      const ping = await client.call<Record<string, unknown>>("ping", {}, 3000);
      revitStatus = { connected: true, ...ping };
    } catch (err) {
      revitStatus = {
        connected: false,
        error: err instanceof Error ? err.message : String(err)
      };
    }

    res.json({
      server: SERVER_NAME,
      version: SERVER_VERSION,
      transport: "streamable-http",
      mcpEndpoint: "/mcp",
      activeSessions: sessions.size,
      revitBridge: {
        host: client.host,
        port: client.port,
        ...revitStatus
      }
    });
  });

  app.post("/mcp", authMiddleware, async (req: Request, res: Response) => {
    try {
      const sessionId = req.headers["mcp-session-id"] as string | undefined;
      let transport: StreamableHTTPServerTransport | undefined;

      if (sessionId && sessions.has(sessionId)) {
        transport = sessions.get(sessionId);
      } else if (!sessionId && isInitializeRequest(req.body)) {
        transport = new StreamableHTTPServerTransport({
          sessionIdGenerator: () => randomUUID(),
          onsessioninitialized: (sid) => {
            sessions.set(sid, transport!);
          }
        });

        transport.onclose = () => {
          if (transport?.sessionId) {
            sessions.delete(transport.sessionId);
          }
        };

        const mcpServer = createRevitMcpServer(client);
        await mcpServer.connect(transport);
      } else {
        res.status(400).json({
          jsonrpc: "2.0",
          error: {
            code: -32000,
            message: "Bad Request: missing valid Mcp-Session-Id or initialize request."
          },
          id: null
        });
        return;
      }

      await transport!.handleRequest(req, res, req.body);
    } catch (err) {
      if (!res.headersSent) {
        res.status(500).json({
          jsonrpc: "2.0",
          error: {
            code: -32603,
            message: err instanceof Error ? err.message : "Internal MCP HTTP error"
          },
          id: null
        });
      }
    }
  });

  app.get("/mcp", authMiddleware, async (req: Request, res: Response) => {
    const sessionId = req.headers["mcp-session-id"] as string | undefined;
    const transport = sessionId ? sessions.get(sessionId) : undefined;
    if (!transport) {
      res.status(400).json({ error: "Invalid or missing Mcp-Session-Id header." });
      return;
    }
    await transport.handleRequest(req, res);
  });

  app.delete("/mcp", authMiddleware, async (req: Request, res: Response) => {
    const sessionId = req.headers["mcp-session-id"] as string | undefined;
    const transport = sessionId ? sessions.get(sessionId) : undefined;
    if (!transport) {
      res.status(400).json({ error: "Invalid or missing Mcp-Session-Id header." });
      return;
    }
    await transport.handleRequest(req, res);
    sessions.delete(sessionId!);
  });

  return new Promise<RunningHttpServer>((resolve, reject) => {
    const httpServer = app.listen(options.port, options.host, () => {
      const addr = httpServer.address();
      const boundPort = typeof addr === "object" && addr ? addr.port : options.port;
      const url = `http://${options.host}:${boundPort}/mcp`;

      console.error(`[revit-mcp] Streamable HTTP MCP server listening at ${url}`);
      console.error(`[revit-mcp] Health check: http://${options.host}:${boundPort}/health`);
      console.error(`[revit-mcp] Bridging to Revit at tcp://${client.host}:${client.port}`);
      if (options.authToken) {
        console.error("[revit-mcp] Bearer authentication: ENABLED");
      }

      resolve({
        httpServer,
        url,
        close: async () => {
          for (const t of sessions.values()) {
            await t.close();
          }
          sessions.clear();
          await new Promise<void>((resClose, rejClose) => {
            httpServer.close((err) => (err ? rejClose(err) : resClose()));
          });
        }
      });
    });

    httpServer.on("error", reject);
  });
}

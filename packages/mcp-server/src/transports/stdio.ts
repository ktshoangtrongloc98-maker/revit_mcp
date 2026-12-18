import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { RevitBridgeClient } from "../bridge/revit-client.js";
import { createRevitMcpServer } from "../server.js";

/**
 * Starts the MCP server over standard input/output (stdio).
 * Ideal for local desktop clients: Antigravity, Claude Desktop, Claude Code, Cursor, Windsurf, VS Code.
 */
export async function startStdioTransport(client: RevitBridgeClient): Promise<void> {
  const server = createRevitMcpServer(client);
  const transport = new StdioServerTransport();
  await server.connect(transport);

  // IMPORTANT: Never write to stdout in stdio mode (stdout is reserved for JSON-RPC frames).
  console.error(
    `[revit-mcp] stdio MCP server ready -> bridging to Revit at tcp://${client.host}:${client.port}`
  );

  const shutdown = () => {
    client.close();
    process.exit(0);
  };
  process.on("SIGINT", shutdown);
  process.on("SIGTERM", shutdown);
}

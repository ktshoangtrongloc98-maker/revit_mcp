import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { RevitBridgeClient } from "./bridge/revit-client.js";
import { registerAllRevitTools } from "./tools/index.js";
import { registerResourcesAndPrompts } from "./resources/index.js";

export const SERVER_NAME = "revit-mcp";
export const SERVER_VERSION = "1.0.0";

export function createRevitMcpServer(client: RevitBridgeClient): McpServer {
  const server = new McpServer(
    {
      name: SERVER_NAME,
      version: SERVER_VERSION
    },
    {
      capabilities: {
        tools: {},
        resources: {},
        prompts: {}
      }
    }
  );

  registerAllRevitTools(server, client);
  registerResourcesAndPrompts(server, client);

  return server;
}

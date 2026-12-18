import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { RevitBridgeClient } from "../bridge/revit-client.js";
import { registerQueryTools } from "./query-tools.js";
import { registerParameterTools } from "./parameter-tools.js";
import { registerModelingTools } from "./modeling-tools.js";
import { registerModifyTools } from "./modify-tools.js";
import { registerViewSheetTools } from "./view-sheet-tools.js";
import { registerScriptTools } from "./script-tools.js";

export function registerAllRevitTools(server: McpServer, client: RevitBridgeClient): void {
  registerQueryTools(server, client);
  registerParameterTools(server, client);
  registerModelingTools(server, client);
  registerModifyTools(server, client);
  registerViewSheetTools(server, client);
  registerScriptTools(server, client);
}

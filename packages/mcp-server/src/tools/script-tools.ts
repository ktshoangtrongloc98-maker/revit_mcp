import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { RevitBridgeClient } from "../bridge/revit-client.js";
import { runBridgeTool } from "./helpers.js";

export function registerScriptTools(server: McpServer, client: RevitBridgeClient): void {
  server.tool(
    "revit_execute_csharp",
    "Compile and execute a custom C# Revit API snippet dynamically inside Autodesk Revit via Roslyn. " +
      "Available globals: 'doc' (Document), 'uiDoc' (UIDocument), 'uiApp' (UIApplication), 'app' (Application), 'args' (JObject), 'Print(msg)', 'MmToFeet(mm)', 'FeetToMm(ft)'. " +
      "Requires the user to enable 'Cho phép C# Script' in Revit Ribbon (HTL TOOL -> AI Bridge). Useful for advanced BIM automation, SlabShapeEditor/Ramp prototyping, and HTL TOOL R&D.",
    {
      code: z
        .string()
        .min(1)
        .describe("C# script expression or statements. Use 'return <value>;' to return JSON-serializable data."),
      description: z
        .string()
        .describe("Clear human-readable summary shown in the Revit confirmation dialog explaining what the script does."),
      useTransaction: z
        .boolean()
        .optional()
        .describe("Wrap execution in a named Revit Transaction (default true; set false for read-only inspection or custom TransactionGroup logic)."),
      transactionName: z.string().optional().describe("Custom Revit Undo transaction name"),
      args: z.record(z.unknown()).optional().describe("Optional JSON arguments object exposed to the script as 'args'"),
      timeoutMs: z.number().int().min(5000).max(300000).optional().describe("Execution timeout in ms (default 60000)")
    },
    async (args) => runBridgeTool(client, "execute_csharp", args, args.timeoutMs)
  );
}

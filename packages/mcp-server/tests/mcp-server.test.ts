import { describe, it, expect, afterEach } from "vitest";
import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { InMemoryTransport } from "@modelcontextprotocol/sdk/inMemory.js";
import { StreamableHTTPClientTransport } from "@modelcontextprotocol/sdk/client/streamableHttp.js";
import { RevitBridgeClient } from "../src/bridge/revit-client.js";
import { createRevitMcpServer } from "../src/server.js";
import { startHttpTransport, type RunningHttpServer } from "../src/transports/http.js";
import { startMockRevitServer, type MockRevitServer } from "./mock-revit-server.js";

describe("Revit MCP Server (End-to-End Tools, Resources, Prompts & HTTP)", () => {
  let mockRevit: MockRevitServer | null = null;
  let bridgeClient: RevitBridgeClient | null = null;
  let httpServer: RunningHttpServer | null = null;

  afterEach(async () => {
    if (httpServer) {
      await httpServer.close();
      httpServer = null;
    }
    bridgeClient?.close();
    bridgeClient = null;
    if (mockRevit) {
      await mockRevit.close();
      mockRevit = null;
    }
  });

  it("registers all 39 tools, 4 resources, and 3 prompts and executes commands end-to-end", async () => {
    mockRevit = await startMockRevitServer();
    bridgeClient = new RevitBridgeClient({ host: mockRevit.host, port: mockRevit.port });
    const mcpServer = createRevitMcpServer(bridgeClient);

    const [clientTransport, serverTransport] = InMemoryTransport.createLinkedPair();
    await mcpServer.connect(serverTransport);

    const mcpClient = new Client({ name: "test-ai-client", version: "1.0.0" });
    await mcpClient.connect(clientTransport);

    // 1. Verify tools count & key tools
    const toolsRes = await mcpClient.listTools();
    expect(toolsRes.tools.length).toBe(39);
    const toolNames = new Set(toolsRes.tools.map((t) => t.name));
    expect(toolNames.has("revit_ping")).toBe(true);
    expect(toolNames.has("revit_create_wall")).toBe(true);
    expect(toolNames.has("revit_override_graphics")).toBe(true);
    expect(toolNames.has("revit_export_view_image")).toBe(true);
    expect(toolNames.has("revit_execute_csharp")).toBe(true);

    // 2. Call revit_create_wall
    const wallRes = await mcpClient.callTool({
      name: "revit_create_wall",
      arguments: {
        levelName: "Tang 1",
        walls: [{ start: { x: 0, y: 0 }, end: { x: 5000, y: 0 }, heightMm: 3000 }]
      }
    });
    expect(wallRes.isError).toBeFalsy();
    const wallPayload = JSON.parse((wallRes.content as Array<{ text: string }>)[0].text);
    expect(wallPayload.count).toBe(1);
    expect(wallPayload.walls[0].id).toBe(5001);

    // 3. Call revit_export_view_image -> returns text + native multimodal image block
    const imgRes = await mcpClient.callTool({
      name: "revit_export_view_image",
      arguments: { pixelSize: 1024 }
    });
    const contentBlocks = imgRes.content as Array<{ type: string; mimeType?: string; data?: string }>;
    expect(contentBlocks).toHaveLength(2);
    expect(contentBlocks[0].type).toBe("text");
    expect(contentBlocks[1].type).toBe("image");
    expect(contentBlocks[1].mimeType).toBe("image/png");

    // 4. Call revit_execute_csharp
    const scriptRes = await mcpClient.callTool({
      name: "revit_execute_csharp",
      arguments: {
        description: "Test HTL Ramp slope calc",
        code: "return new { slopePercent = 12.5 };"
      }
    });
    expect(scriptRes.isError).toBeFalsy();
    const scriptPayload = JSON.parse((scriptRes.content as Array<{ text: string }>)[0].text);
    expect(scriptPayload.ok).toBe(true);
    expect(scriptPayload.result.slopePercent).toBe(12.5);

    // 5. Verify resources
    const resources = await mcpClient.listResources();
    expect(resources.resources.length).toBe(4);
    const summary = await mcpClient.readResource({ uri: "revit://document/summary" });
    expect((summary.contents[0] as { text: string }).text).toContain("NhaPho_HTL.rvt");

    // 6. Verify prompts including HTL TOOL assistant
    const prompts = await mcpClient.listPrompts();
    expect(prompts.prompts.length).toBe(3);
    const htlPrompt = await mcpClient.getPrompt({
      name: "revit-htl-tool-assistant",
      arguments: { task: "Check Ramp 2D View Range" }
    });
    expect(htlPrompt.messages[0].content).toMatchObject({
      type: "text"
    });

    await mcpClient.close();
  });

  it("serves Streamable HTTP (/mcp & /health) with Bearer auth for ChatGPT and remote AI clients", async () => {
    mockRevit = await startMockRevitServer();
    bridgeClient = new RevitBridgeClient({ host: mockRevit.host, port: mockRevit.port });

    httpServer = await startHttpTransport(bridgeClient, {
      host: "127.0.0.1",
      port: 0,
      authToken: "chatgpt-bearer-123"
    });

    const baseUrl = httpServer.url.replace(/\/mcp$/, "");

    // Health check reports live Revit 2026 connectivity
    const healthResp = await fetch(`${baseUrl}/health`);
    expect(healthResp.status).toBe(200);
    const healthJson = (await healthResp.json()) as { revitBridge: { connected: boolean; revitVersionNumber: string } };
    expect(healthJson.revitBridge.connected).toBe(true);
    expect(healthJson.revitBridge.revitVersionNumber).toBe("2026");

    // Unauthorized request rejected with 401
    const unauthResp = await fetch(httpServer.url, {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify({ jsonrpc: "2.0", id: 1, method: "initialize", params: {} })
    });
    expect(unauthResp.status).toBe(401);

    // Authorized MCP Client over StreamableHTTPClientTransport succeeds
    const transport = new StreamableHTTPClientTransport(new URL(httpServer.url), {
      requestInit: {
        headers: {
          Authorization: "Bearer chatgpt-bearer-123"
        }
      }
    });
    const mcpClient = new Client({ name: "chatgpt-remote-client", version: "1.0.0" });
    await mcpClient.connect(transport);

    const pingResult = await mcpClient.callTool({ name: "revit_ping", arguments: {} });
    expect(pingResult.isError).toBeFalsy();
    const pingText = (pingResult.content as Array<{ text: string }>)[0].text;
    expect(pingText).toContain("Autodesk Revit 2026");

    await mcpClient.close();
  });
});

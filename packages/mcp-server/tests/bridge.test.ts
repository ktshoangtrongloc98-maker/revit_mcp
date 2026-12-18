import { describe, it, expect, afterEach } from "vitest";
import { RevitBridgeClient } from "../src/bridge/revit-client.js";
import { RevitBridgeError } from "../src/bridge/types.js";
import { startMockRevitServer, type MockRevitServer } from "./mock-revit-server.js";

describe("RevitBridgeClient (TCP NDJSON JSON-RPC 2.0)", () => {
  let mockServer: MockRevitServer | null = null;
  let client: RevitBridgeClient | null = null;

  afterEach(async () => {
    client?.close();
    client = null;
    if (mockServer) {
      await mockServer.close();
      mockServer = null;
    }
  });

  it("connects, sends concurrent JSON-RPC calls, and matches responses by ID", async () => {
    mockServer = await startMockRevitServer();
    client = new RevitBridgeClient({ host: mockServer.host, port: mockServer.port });

    const [ping, levels] = await Promise.all([
      client.call<{ ok: boolean; revitVersionNumber: string }>("ping"),
      client.call<{ count: number }>("list_levels")
    ]);

    expect(ping.ok).toBe(true);
    expect(ping.revitVersionNumber).toBe("2026");
    expect(levels.count).toBe(2);
    expect(mockServer.requests).toHaveLength(2);
  });

  it("enforces shared authToken when configured on Revit bridge", async () => {
    mockServer = await startMockRevitServer(undefined, { authToken: "secret-htl-2026" });

    const badClient = new RevitBridgeClient({
      host: mockServer.host,
      port: mockServer.port,
      authToken: "wrong-token"
    });
    await expect(badClient.call("ping")).rejects.toMatchObject({
      name: "RevitBridgeError",
      code: -32002
    });
    badClient.close();

    client = new RevitBridgeClient({
      host: mockServer.host,
      port: mockServer.port,
      authToken: "secret-htl-2026"
    });
    const res = await client.call<{ ok: boolean }>("ping");
    expect(res.ok).toBe(true);
  });

  it("returns actionable connection error when Revit Add-in is offline", async () => {
    client = new RevitBridgeClient({ host: "127.0.0.1", port: 59997 });
    try {
      await client.call("ping");
      expect.unreachable("Should have thrown RevitBridgeError");
    } catch (err) {
      expect(err).toBeInstanceOf(RevitBridgeError);
      expect((err as RevitBridgeError).message).toContain("HTL TOOL -> AI Bridge (MCP)");
    }
  });
});

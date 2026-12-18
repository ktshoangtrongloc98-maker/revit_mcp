import { describe, it, expect } from "vitest";
import { generateClientConfig } from "../src/config-generator.js";

describe("generateClientConfig", () => {
  const baseOpts = {
    serverEntryPath: "/opt/revit_mcp/packages/mcp-server/dist/index.js",
    revitHost: "127.0.0.1",
    revitPort: 48884,
    httpPort: 3333,
    httpAuthToken: "demo-token"
  };

  it("generates configs for Antigravity, Claude, Cursor, VS Code, and ChatGPT", () => {
    const all = generateClientConfig("all", baseOpts);
    expect(all).toContain("Antigravity");
    expect(all).toContain("Claude Desktop");
    expect(all).toContain("Claude Code");
    expect(all).toContain("Cursor");
    expect(all).toContain("VS Code");
    expect(all).toContain("ChatGPT");
    expect(all).toContain("cloudflared tunnel --url http://127.0.0.1:3333");
    expect(all).toContain("--auth-token demo-token");
  });

  it("includes REVIT_MCP_TOKEN when revitToken is supplied", () => {
    const cfg = generateClientConfig("antigravity", { ...baseOpts, revitToken: "bridge-secret" });
    expect(cfg).toContain('"REVIT_MCP_TOKEN": "bridge-secret"');
  });
});

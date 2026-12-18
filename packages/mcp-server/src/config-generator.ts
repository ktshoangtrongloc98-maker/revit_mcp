import path from "node:path";

export type SupportedClient =
  | "antigravity"
  | "claude-desktop"
  | "claude-code"
  | "cursor"
  | "vscode"
  | "chatgpt"
  | "all";

export interface ConfigGeneratorOptions {
  serverEntryPath: string;
  revitHost: string;
  revitPort: number;
  revitToken?: string;
  httpPort?: number;
  httpAuthToken?: string;
}

export function generateClientConfig(
  client: SupportedClient,
  opts: ConfigGeneratorOptions
): string {
  const normalizedPath = path.resolve(opts.serverEntryPath).replace(/\\/g, "/");
  const envObj: Record<string, string> = {
    REVIT_MCP_HOST: opts.revitHost,
    REVIT_MCP_PORT: String(opts.revitPort),
    ...(opts.revitToken ? { REVIT_MCP_TOKEN: opts.revitToken } : {})
  };

  const stdioServerEntry = {
    command: "node",
    args: [normalizedPath],
    env: envObj
  };

  const httpPort = opts.httpPort ?? 3333;
  const httpAuthFlag = opts.httpAuthToken ? ` --auth-token ${opts.httpAuthToken}` : "";

  const sections: Record<Exclude<SupportedClient, "all">, string> = {
    antigravity: [
      "=== Antigravity (MCP Servers config) ===",
      "Add to Antigravity MCP config (mcp_config.json / Customizations -> MCP Servers):",
      JSON.stringify({ mcpServers: { "revit-mcp": stdioServerEntry } }, null, 2)
    ].join("\n"),

    "claude-desktop": [
      "=== Claude Desktop (Windows: %APPDATA%\\Claude\\claude_desktop_config.json) ===",
      JSON.stringify({ mcpServers: { "revit-mcp": stdioServerEntry } }, null, 2)
    ].join("\n"),

    "claude-code": [
      "=== Claude Code CLI ===",
      `claude mcp add revit-mcp -- node "${normalizedPath}"`
    ].join("\n"),

    cursor: [
      "=== Cursor (.cursor/mcp.json) ===",
      JSON.stringify({ mcpServers: { "revit-mcp": stdioServerEntry } }, null, 2)
    ].join("\n"),

    vscode: [
      "=== VS Code Copilot (.vscode/mcp.json) ===",
      JSON.stringify(
        {
          servers: {
            "revit-mcp": {
              type: "stdio",
              ...stdioServerEntry
            }
          }
        },
        null,
        2
      )
    ].join("\n"),

    chatgpt: [
      "=== ChatGPT (Remote MCP Connector over Streamable HTTP) ===",
      "1. Start the Streamable HTTP MCP server on your Revit Windows PC:",
      `   node "${normalizedPath}" --transport http --port ${httpPort} --revit-host ${opts.revitHost} --revit-port ${opts.revitPort}${httpAuthFlag}`,
      "2. Expose it over HTTPS with Cloudflare Tunnel (free, zero config):",
      `   cloudflared tunnel --url http://127.0.0.1:${httpPort}`,
      "3. In ChatGPT -> Settings -> Connectors / Apps -> Add Custom MCP Server:",
      "   URL: https://<your-tunnel-domain>.trycloudflare.com/mcp",
      opts.httpAuthToken
        ? `   Authentication: Bearer Token (${opts.httpAuthToken})`
        : "   Tip: Pass --auth-token <secret> when exposing over a tunnel!"
    ].join("\n")
  };

  if (client === "all") {
    return Object.values(sections).join("\n\n");
  }

  return sections[client];
}

#!/usr/bin/env node
import { fileURLToPath } from "node:url";
import { RevitBridgeClient } from "./bridge/revit-client.js";
import { startStdioTransport } from "./transports/stdio.js";
import { startHttpTransport } from "./transports/http.js";
import { generateClientConfig, type SupportedClient } from "./config-generator.js";

function parseArgs(argv: string[]) {
  const args = argv.slice(2);
  const subcommand = args[0] && !args[0].startsWith("-") ? args[0] : "serve";
  const flags = new Map<string, string>();

  for (let i = subcommand === "serve" ? 0 : 1; i < args.length; i++) {
    const key = args[i];
    if (key.startsWith("--")) {
      const next = args[i + 1];
      if (next && !next.startsWith("--")) {
        flags.set(key.slice(2), next);
        i++;
      } else {
        flags.set(key.slice(2), "true");
      }
    }
  }

  return { subcommand, flags };
}

function printHelp(): void {
  console.log(`
HTL TOOL — Universal Revit MCP Server (v1.0.0)
Connects Antigravity, Claude, ChatGPT, Cursor, VS Code, and any MCP client to Autodesk Revit 2022-2026.

Usage:
  revit-mcp [options]
  revit-mcp init-config [--client antigravity|claude-desktop|claude-code|cursor|vscode|chatgpt|all]

Options:
  --transport <stdio|http>    Transport mode (default: stdio)
  --host <ip>                 HTTP bind host (default: 127.0.0.1)
  --port <num>                HTTP listen port (default: 3333)
  --auth-token <secret>       Bearer token required for HTTP /mcp requests (env: MCP_HTTP_AUTH_TOKEN)
  --revit-host <ip>           Revit Add-in TCP host (default: 127.0.0.1, env: REVIT_MCP_HOST)
  --revit-port <num>          Revit Add-in TCP port (default: 48884, env: REVIT_MCP_PORT)
  --revit-token <secret>      Revit Add-in shared token (env: REVIT_MCP_TOKEN)
  --help                      Show this help message
`);
}

async function main(): Promise<void> {
  const { subcommand, flags } = parseArgs(process.argv);

  if (flags.has("help") || subcommand === "help") {
    printHelp();
    return;
  }

  const revitHost = flags.get("revit-host") ?? process.env.REVIT_MCP_HOST ?? "127.0.0.1";
  const revitPort = Number(flags.get("revit-port") ?? process.env.REVIT_MCP_PORT ?? 48884);
  const revitToken = flags.get("revit-token") ?? process.env.REVIT_MCP_TOKEN;

  if (subcommand === "init-config") {
    const clientArg = (flags.get("client") ?? "all") as SupportedClient;
    const validClients: SupportedClient[] = [
      "antigravity",
      "claude-desktop",
      "claude-code",
      "cursor",
      "vscode",
      "chatgpt",
      "all"
    ];
    if (!validClients.includes(clientArg)) {
      console.error(`Unknown client '${clientArg}'. Valid options: ${validClients.join(", ")}`);
      process.exit(1);
    }

    const entryPath = fileURLToPath(import.meta.url);
    const output = generateClientConfig(clientArg, {
      serverEntryPath: entryPath,
      revitHost,
      revitPort,
      revitToken,
      httpPort: Number(flags.get("port") ?? 3333),
      httpAuthToken: flags.get("auth-token") ?? process.env.MCP_HTTP_AUTH_TOKEN
    });
    console.log(output);
    return;
  }

  const client = new RevitBridgeClient({
    host: revitHost,
    port: revitPort,
    authToken: revitToken
  });

  const transport = (flags.get("transport") ?? process.env.REVIT_MCP_TRANSPORT ?? "stdio").toLowerCase();

  if (transport === "http") {
    const httpHost = flags.get("host") ?? process.env.MCP_HTTP_HOST ?? "127.0.0.1";
    const httpPort = Number(flags.get("port") ?? process.env.MCP_HTTP_PORT ?? 3333);
    const authToken = flags.get("auth-token") ?? process.env.MCP_HTTP_AUTH_TOKEN;

    const running = await startHttpTransport(client, {
      host: httpHost,
      port: httpPort,
      authToken
    });

    const shutdown = async () => {
      await running.close();
      client.close();
      process.exit(0);
    };
    process.on("SIGINT", () => void shutdown());
    process.on("SIGTERM", () => void shutdown());
    return;
  }

  await startStdioTransport(client);
}

main().catch((err) => {
  console.error("[revit-mcp] Fatal error:", err);
  process.exit(1);
});

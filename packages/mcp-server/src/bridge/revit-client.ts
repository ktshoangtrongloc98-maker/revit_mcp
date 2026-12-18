import net from "node:net";
import { JsonRpcRequest, JsonRpcResponse, RevitBridgeError, RevitBridgeOptions } from "./types.js";

interface PendingRequest {
  resolve: (value: unknown) => void;
  reject: (reason: unknown) => void;
  timer: NodeJS.Timeout;
}

/**
 * Resilient newline-delimited JSON-RPC 2.0 TCP client connecting the MCP Server
 * to the C# Revit MCP Add-in (default 127.0.0.1:48884).
 */
export class RevitBridgeClient {
  public readonly host: string;
  public readonly port: number;
  private readonly authToken?: string;
  private readonly defaultTimeoutMs: number;

  private socket: net.Socket | null = null;
  private connectingPromise: Promise<net.Socket> | null = null;
  private buffer = "";
  private nextId = 1;
  private readonly pending = new Map<number, PendingRequest>();

  constructor(options: RevitBridgeOptions = {}) {
    this.host = options.host ?? process.env.REVIT_MCP_HOST ?? "127.0.0.1";
    this.port = options.port ?? Number(process.env.REVIT_MCP_PORT ?? 48884);
    this.authToken = options.authToken ?? process.env.REVIT_MCP_TOKEN ?? undefined;
    this.defaultTimeoutMs = options.timeoutMs ?? Number(process.env.REVIT_MCP_TIMEOUT_MS ?? 60000);
  }

  public async call<T = unknown>(
    method: string,
    params: Record<string, unknown> = {},
    timeoutMs: number = this.defaultTimeoutMs
  ): Promise<T> {
    const sock = await this.ensureConnected();
    const id = this.nextId++;

    const request: JsonRpcRequest = {
      jsonrpc: "2.0",
      id,
      method,
      params,
      ...(this.authToken ? { authToken: this.authToken } : {})
    };

    return new Promise<T>((resolve, reject) => {
      const timer = setTimeout(() => {
        this.pending.delete(id);
        reject(
          new RevitBridgeError(
            -32005,
            `Timed out waiting for Revit to complete '${method}' after ${Math.round(timeoutMs / 1000)}s. ` +
              `Check whether a modal dialog is open in Revit.`
          )
        );
      }, timeoutMs);

      this.pending.set(id, {
        resolve: (v) => resolve(v as T),
        reject,
        timer
      });

      const payload = JSON.stringify(request) + "\n";
      sock.write(payload, "utf8", (err) => {
        if (err) {
          clearTimeout(timer);
          this.pending.delete(id);
          this.resetSocket();
          reject(
            new RevitBridgeError(
              -32000,
              `Failed sending '${method}' to Revit (${this.host}:${this.port}): ${err.message}`
            )
          );
        }
      });
    });
  }

  public close(): void {
    this.rejectAllPending(new RevitBridgeError(-32000, "Revit bridge client closed."));
    this.resetSocket();
  }

  private async ensureConnected(): Promise<net.Socket> {
    if (this.socket && !this.socket.destroyed && this.socket.writable) {
      return this.socket;
    }

    if (this.connectingPromise) {
      return this.connectingPromise;
    }

    this.connectingPromise = new Promise<net.Socket>((resolve, reject) => {
      const sock = net.createConnection({ host: this.host, port: this.port });
      let settled = false;

      const connectTimer = setTimeout(() => {
        if (!settled) {
          settled = true;
          sock.destroy();
          this.connectingPromise = null;
          reject(this.buildConnectionHelpError("Connection timed out"));
        }
      }, 5000);

      sock.once("connect", () => {
        clearTimeout(connectTimer);
        if (settled) return;
        settled = true;
        sock.setNoDelay(true);
        this.socket = sock;
        this.connectingPromise = null;
        this.attachListeners(sock);
        resolve(sock);
      });

      sock.once("error", (err) => {
        clearTimeout(connectTimer);
        if (!settled) {
          settled = true;
          this.connectingPromise = null;
          reject(this.buildConnectionHelpError(err.message));
        }
      });
    });

    return this.connectingPromise;
  }

  private attachListeners(sock: net.Socket): void {
    sock.setEncoding("utf8");

    sock.on("data", (chunk: string) => {
      this.buffer += chunk;
      let newlineIdx = this.buffer.indexOf("\n");
      while (newlineIdx !== -1) {
        const line = this.buffer.slice(0, newlineIdx).trim();
        this.buffer = this.buffer.slice(newlineIdx + 1);
        if (line.length > 0) {
          this.handleResponseLine(line);
        }
        newlineIdx = this.buffer.indexOf("\n");
      }
    });

    sock.on("error", (err) => {
      this.rejectAllPending(
        new RevitBridgeError(-32000, `Revit TCP bridge error: ${err.message}`)
      );
      this.resetSocket();
    });

    sock.on("close", () => {
      this.rejectAllPending(
        new RevitBridgeError(
          -32000,
          `Connection to Revit (${this.host}:${this.port}) closed unexpectedly.`
        )
      );
      this.resetSocket();
    });
  }

  private handleResponseLine(line: string): void {
    let response: JsonRpcResponse;
    try {
      response = JSON.parse(line) as JsonRpcResponse;
    } catch {
      return;
    }

    if (typeof response.id !== "number") return;
    const entry = this.pending.get(response.id);
    if (!entry) return;

    clearTimeout(entry.timer);
    this.pending.delete(response.id);

    if (response.error) {
      entry.reject(
        new RevitBridgeError(response.error.code, response.error.message, response.error.data)
      );
    } else {
      entry.resolve(response.result);
    }
  }

  private rejectAllPending(err: Error): void {
    for (const [id, entry] of this.pending.entries()) {
      clearTimeout(entry.timer);
      entry.reject(err);
      this.pending.delete(id);
    }
  }

  private resetSocket(): void {
    if (this.socket) {
      this.socket.removeAllListeners();
      this.socket.destroy();
      this.socket = null;
    }
    this.buffer = "";
  }

  private buildConnectionHelpError(reason: string): RevitBridgeError {
    return new RevitBridgeError(
      -32000,
      `Cannot connect to Revit MCP Bridge at tcp://${this.host}:${this.port} (${reason}). ` +
        `Ensure Autodesk Revit 2026 (or 2022-2025) is open and 'HTL TOOL -> AI Bridge (MCP)' is started.`
    );
  }
}

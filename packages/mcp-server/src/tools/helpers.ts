import { z } from "zod";
import { RevitBridgeClient } from "../bridge/revit-client.js";
import { RevitBridgeError } from "../bridge/types.js";

export const PointMmSchema = z.object({
  x: z.number().describe("X coordinate in millimeters (mm)"),
  y: z.number().describe("Y coordinate in millimeters (mm)"),
  z: z.number().optional().describe("Optional Z coordinate in millimeters (mm)")
});

export function okJson(data: unknown) {
  return {
    content: [
      {
        type: "text" as const,
        text: JSON.stringify(data, null, 2)
      }
    ]
  };
}

export function errResult(err: unknown) {
  if (err instanceof RevitBridgeError) {
    return {
      isError: true,
      content: [
        {
          type: "text" as const,
          text: JSON.stringify(
            {
              error: true,
              code: err.code,
              message: err.message,
              ...(err.data !== undefined ? { data: err.data } : {})
            },
            null,
            2
          )
        }
      ]
    };
  }

  return {
    isError: true,
    content: [
      {
        type: "text" as const,
        text: err instanceof Error ? err.message : String(err)
      }
    ]
  };
}

export async function runBridgeTool(
  client: RevitBridgeClient,
  method: string,
  params: Record<string, unknown> = {},
  timeoutMs?: number
) {
  try {
    const result = await client.call(method, params, timeoutMs);
    return okJson(result);
  } catch (err) {
    return errResult(err);
  }
}

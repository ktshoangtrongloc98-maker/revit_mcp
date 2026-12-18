# Hướng dẫn kết nối các nhà cung cấp AI với Revit MCP

Revit MCP hỗ trợ đồng thời **2 chuẩn truyền tải MCP**:
1. **`stdio`** — Dành cho các ứng dụng AI chạy trên cùng máy Windows với Autodesk Revit (**Antigravity, Claude Desktop, Claude Code, Cursor, Windsurf, VS Code**).
2. **`Streamable HTTP` (`/mcp`)** — Dành cho các AI chạy trên nền web/cloud (**ChatGPT Remote MCP / Connectors**, Antigravity Remote, hoặc workflow tự động hóa).

---

## 0. Chuẩn bị chung

1. Đảm bảo đã build `packages/mcp-server`:
   ```powershell
   cd C:\path\to\revit_mcp\packages\mcp-server
   npm install
   npm run build
   ```
2. Mở **Autodesk Revit 2026** (hoặc 2022–2025) và mở một file dự án `.rvt`.
3. Kiểm tra tab **`HTL TOOL` → `AI Bridge (MCP)` → `Bảng Điều Khiển & Log`**: trạng thái là **`ĐANG CHẠY (ONLINE)`** tại `tcp://127.0.0.1:48884`.

Bạn có thể sinh sẵn toàn bộ cấu hình bên dưới bằng lệnh:
```powershell
node C:\path\to\revit_mcp\packages\mcp-server\dist\index.js init-config --client all
```

---

## 1. Kết nối với Antigravity

Mở cấu hình MCP trong Antigravity (**Customizations → MCP Servers** hoặc file `mcp_config.json`) và thêm:

```json
{
  "mcpServers": {
    "revit-mcp": {
      "command": "node",
      "args": ["C:/path/to/revit_mcp/packages/mcp-server/dist/index.js"],
      "env": {
        "REVIT_MCP_HOST": "127.0.0.1",
        "REVIT_MCP_PORT": "48884"
      }
    }
  }
}
```

Sau khi lưu, thử hỏi Antigravity:
> *"Hãy gọi `revit_ping` và `revit_get_document_info` để kiểm tra dự án Revit 2026 tôi đang mở."*

---

## 2. Kết nối với Claude Desktop

Mở file `%APPDATA%\Claude\claude_desktop_config.json` trên Windows và thêm:

```json
{
  "mcpServers": {
    "revit-mcp": {
      "command": "node",
      "args": ["C:/path/to/revit_mcp/packages/mcp-server/dist/index.js"],
      "env": {
        "REVIT_MCP_HOST": "127.0.0.1",
        "REVIT_MCP_PORT": "48884"
      }
    }
  }
}
```

Khởi động lại Claude Desktop → biểu tượng công cụ MCP sẽ hiển thị **39 công cụ `revit_*`**.

---

## 3. Kết nối với Claude Code CLI

Chạy 1 lệnh duy nhất:

```powershell
claude mcp add revit-mcp -- node "C:/path/to/revit_mcp/packages/mcp-server/dist/index.js"
```

---

## 4. Kết nối với Cursor / Windsurf

Thêm vào `.cursor/mcp.json` (hoặc `~/.cursor/mcp.json`):

```json
{
  "mcpServers": {
    "revit-mcp": {
      "command": "node",
      "args": ["C:/path/to/revit_mcp/packages/mcp-server/dist/index.js"],
      "env": {
        "REVIT_MCP_HOST": "127.0.0.1",
        "REVIT_MCP_PORT": "48884"
      }
    }
  }
}
```

---

## 5. Kết nối với VS Code (GitHub Copilot MCP)

Tạo hoặc cập nhật `.vscode/mcp.json`:

```json
{
  "servers": {
    "revit-mcp": {
      "type": "stdio",
      "command": "node",
      "args": ["C:/path/to/revit_mcp/packages/mcp-server/dist/index.js"],
      "env": {
        "REVIT_MCP_HOST": "127.0.0.1",
        "REVIT_MCP_PORT": "48884"
      }
    }
  }
}
```

---

## 6. Kết nối với ChatGPT (Remote MCP / Connectors) & Remote AI

Vì ChatGPT chạy trên cloud của OpenAI nên cần kết nối tới máy Windows đang mở Revit qua **Streamable HTTP (`/mcp`)** kết hợp HTTPS Tunnel:

### Bước 1: Chạy MCP Server ở chế độ HTTP có bảo mật Bearer Token
```powershell
node C:\path\to\revit_mcp\packages\mcp-server\dist\index.js `
  --transport http `
  --host 127.0.0.1 `
  --port 3333 `
  --auth-token "MAT_KHAU_BI_MAT_CUA_BAN"
```

Kiểm tra server sống bằng trình duyệt hoặc PowerShell:
```powershell
curl http://127.0.0.1:3333/health
```

### Bước 2: Mở HTTPS Tunnel công khai an toàn bằng Cloudflare Tunnel (miễn phí)
Cài `cloudflared` (`winget install Cloudflare.cloudflared`), sau đó chạy:
```powershell
cloudflared tunnel --url http://127.0.0.1:3333
```
Bạn sẽ nhận được đường dẫn HTTPS dạng: `https://something-random.trycloudflare.com`.

### Bước 3: Thêm vào ChatGPT
1. Mở **ChatGPT → Settings → Connectors / Apps → Add Custom MCP Server** (hoặc Developer Mode).
2. Nhập **MCP Server URL**: `https://something-random.trycloudflare.com/mcp`
3. Chọn **Authentication: Bearer Token** và nhập đúng `MAT_KHAU_BI_MAT_CUA_BAN`.
4. Lưu và bắt đầu ra lệnh cho ChatGPT vẽ hoặc kiểm tra trực tiếp trên Revit 2026!

> **Lưu ý bảo mật:** Luôn dùng `--auth-token` khi mở tunnel ra Internet, và đóng `cloudflared` khi không sử dụng.

---

## 7. Sử dụng với bất kỳ nhà cung cấp AI nào khác (Gemini CLI, OpenAI Agents SDK, n8n, LangChain, CrewAI...)

- Nếu nền tảng hỗ trợ **MCP stdio**: trỏ command tới `node C:/path/to/revit_mcp/packages/mcp-server/dist/index.js`.
- Nếu nền tảng hỗ trợ **MCP Streamable HTTP**: chạy `--transport http --port 3333` và trỏ endpoint tới `http://127.0.0.1:3333/mcp`.

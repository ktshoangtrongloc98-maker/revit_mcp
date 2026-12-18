# Revit MCP — Cầu nối AI đa nền tảng cho Autodesk Revit (HTL TOOL Edition)

Cầu nối chuẩn **Model Context Protocol (MCP)** giúp kết nối **Antigravity, Claude (Desktop / Code), ChatGPT (Remote MCP), Cursor, Windsurf, VS Code Copilot** hoặc bất kỳ nhà cung cấp AI nào hỗ trợ MCP để **vẽ, chỉnh sửa, kiểm tra và quản lý trực tiếp trên Autodesk Revit**.

> **Ưu tiên hàng đầu: Autodesk Revit 2026 (.NET 8) & hệ sinh thái HTL TOOL**, đồng thời hỗ trợ đa phiên bản **Revit 2022–2026** (multi-target `.NET Framework 4.8` & `.NET 8.0-windows`).

---

## Kiến trúc tổng quan

```
Antigravity / Claude / Cursor / VS Code (stdio)     ChatGPT / Remote AI (Streamable HTTP + Tunnel)
                      │                                                │
                      └───────────────────────┬────────────────────────┘
                                              ▼
                       Revit MCP Server (TypeScript / Node.js)
                       packages/mcp-server/  (39 Tools · 4 Resources · 3 Prompts)
                                              │
                         Local TCP JSON-RPC 2.0 (127.0.0.1:48884)
                                              ▼
                       HTL TOOL — AI Bridge Add-in (C# / Revit API)
                       packages/revit-addin/  (Tab Ribbon "HTL TOOL" -> "AI Bridge (MCP)")
                       • ExternalEvent + ConcurrentQueue (an toàn luồng UI Revit)
                       • Named Revit Transactions (hỗ trợ Ctrl+Z hoàn chỉnh)
                       • Roslyn C# Script động (mặc định TẮT, bật/tắt + xác nhận an toàn)
```

---

## Tính năng chính (v1.0)

| Nhóm tính năng | Công cụ tiêu biểu |
|---|---|
| **1. Truy vấn & Quản lý mô hình** | `revit_ping`, `revit_get_document_info` (kèm **View Range** cho HTL TOOL), `revit_list_levels`, `revit_list_grids`, `revit_list_categories`, `revit_list_family_types`, `revit_query_elements`, `revit_get_element_details`, `revit_get_selected_elements`, `revit_select_elements` |
| **2. Thông số, Thống kê & Kiểm tra** | `revit_get_parameters`, `revit_set_parameters` (cập nhật hàng loạt), `revit_list_schedules`, `revit_get_schedule_data` (trích xuất bảng khối lượng/BOM), `revit_list_rooms`, `revit_get_warnings` |
| **3. Vẽ & Dựng hình trực tiếp (đơn vị mm)** | `revit_create_level`, `revit_create_grid`, `revit_create_wall`, `revit_create_floor`, `revit_create_column`, `revit_create_beam`, `revit_place_hosted_family` (Cửa đi / Cửa sổ), `revit_place_family_instance`, `revit_create_room`, `revit_create_model_lines` |
| **4. Chỉnh sửa đối tượng** | `revit_move_elements`, `revit_rotate_elements`, `revit_copy_elements` (hỗ trợ nhân bản mảng tuyến tính), `revit_delete_elements` |
| **5. Bản vẽ, View/Sheet & Hiển thị** | `revit_list_views`, `revit_create_view` (FloorPlan / CeilingPlan / 3D / Section), `revit_list_sheets`, `revit_create_sheet`, `revit_place_viewport`, `revit_create_annotation` (Text / Detail Line / Tag / Dimension), `revit_override_graphics` (tô màu RGB / ẩn / cô lập), `revit_export_view_image` (xuất PNG để AI đa phương thức *nhìn thấy* mô hình!) |
| **6. Mở rộng nâng cao cho HTL TOOL** | `revit_execute_csharp` — chạy mã C# Revit API động bằng Roslyn để thử nghiệm nhanh các tính năng mới cho **HTL TOOL** (như SlabShapeEditor, Ramp 3D/2D, View Range...). **Mặc định TẮT**, chỉ chạy khi bạn bật trong Ribbon Revit và xác nhận hộp thoại! |

---

## Cài đặt nhanh cho Autodesk Revit 2026 + HTL TOOL

### Bước 1: Cài Revit Add-in (Revit 2026)

**Cách A — Tải trực tiếp bản phát hành mới nhất từ GitHub Releases (khuyến nghị, không cần cài .NET SDK):**
1. Vào trang **[Releases (Latest)](https://github.com/ktshoangtrongloc98-maker/revit_mcp/releases/latest)** (tự động tạo phiên bản mới nhất sau mỗi lần Merge vào `main`).
2. Tải **`RevitMCP_Revit2026_Setup_vX.X.X.zip`**, giải nén toàn bộ và nhấp đúp **`CaiDat_RevitMCP_Revit2026.bat`**.
3. Tải thêm **`RevitMCP_Server_vX.X.X.zip`** nếu không muốn tự build TypeScript MCP Server.

**Cách B — Build từ mã nguồn trên máy Windows (cần .NET 8 SDK):**
```powershell
# Build & đóng gói cho Revit 2026 (mặc định)
.\scripts\build-addin.ps1 -RevitVersion 2026 -PackageZip

# Cài đặt trực tiếp vào %APPDATA%\Autodesk\Revit\Addins\2026
.\scripts\Install_RevitMCP_Revit2026.ps1 -RevitVersion 2026
```
*(Để build thêm cho Revit 2022–2025: `.\scripts\build-addin.ps1 -All`)*

Sau khi cài:
1. Mở **Autodesk Revit 2026** → chọn **Always Load**.
2. Mở tab Ribbon **`HTL TOOL`** → bạn sẽ thấy nhóm **`AI Bridge (MCP)`** nằm cạnh nhóm **`Ramp Dốc`** của HTL TOOL!
3. Cầu nối TCP tự động khởi chạy tại `127.0.0.1:48884`.

### Bước 2: Build MCP Server (Node.js >= 20)

```bash
cd packages/mcp-server
npm install
npm run build
```

Tạo nhanh file cấu hình cho mọi công cụ AI bằng CLI tích hợp:
```bash
node dist/index.js init-config --client all
# Hoặc chọn riêng từng công cụ:
node dist/index.js init-config --client antigravity
node dist/index.js init-config --client claude-desktop
node dist/index.js init-config --client chatgpt
```

### Bước 3: Kết nối với AI bạn muốn dùng

Xem hướng dẫn chi tiết từng nền tảng trong [docs/AI_CLIENTS_SETUP.md](docs/AI_CLIENTS_SETUP.md):
- **Antigravity**: dán cấu hình `stdio` vào MCP Servers.
- **Claude Desktop / Claude Code / Cursor / VS Code**: dán cấu hình `stdio` (chạy cục bộ cực nhanh).
- **ChatGPT (Remote MCP / Connectors)**: chạy chế độ `--transport http --port 3333 --auth-token <secret>` và mở HTTPS tunnel bằng Cloudflare Tunnel (`cloudflared tunnel --url http://127.0.0.1:3333`).

---

## Tích hợp & mở rộng cùng HTL TOOL

Add-in được thiết kế để trở thành nền tảng AI chung cho bộ công cụ **HTL TOOL**:
1. **Dùng chung Tab Ribbon `"HTL TOOL"`**: không làm rối thanh công cụ Revit.
2. **Đọc sẵn `ViewRange` (Cut Plane, Top/Bottom Clip, View Depth theo mm)** trong `revit_get_document_info` và `revit_list_views` — phục vụ trực tiếp việc nghiên cứu ký hiệu 2D theo View Range của HTL TOOL.
3. **API đăng ký lệnh mở rộng (`App.Router.Register(...)`)**: mọi module tương lai của HTL TOOL (Ramp, Cầu thang, Kết cấu, MEP, KTTC...) đều có thể đăng ký thêm lệnh MCP riêng vào `RevitMCP.Addin.App.Router` để AI gọi trực tiếp.
4. **Hỗ trợ Prompt `revit-htl-tool-assistant`** tối ưu sẵn cho quy trình kiểm thử và phát triển HTL TOOL trên Revit 2026.

---

## Tài liệu chi tiết

- [Hướng dẫn kết nối Antigravity, ChatGPT, Claude, Cursor, VS Code](docs/AI_CLIENTS_SETUP.md)
- [Kiến trúc kỹ thuật, đa luồng Revit & bảo mật](docs/ARCHITECTURE.md)
- [Danh mục đầy đủ 39 MCP Tools, 4 Resources & 3 Prompts](docs/TOOLS_REFERENCE.md)

## Giấy phép

MIT License — Phát triển cho cộng đồng BIM & hệ sinh thái **HTL TOOL**.
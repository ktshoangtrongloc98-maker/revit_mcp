# Kiến trúc kỹ thuật — Revit MCP Bridge (HTL TOOL Edition)

## 1. Tại sao tách làm 2 tầng (C# Add-in + TypeScript MCP Server)?

| Thành phần | Vai trò | Lợi thế |
|---|---|---|
| **C# Revit Add-in** (`packages/revit-addin`) | Chạy trực tiếp bên trong tiến trình `Revit.exe`, điều phối `ExternalEvent` và gọi `RevitAPI.dll` / `RevitAPIUI.dll`. | Hỗ trợ đồng thời `.NET Framework 4.8` (Revit 2022–2024) và `.NET 8.0-windows` (Revit 2025–2026), kiểm soát tuyệt đối Transaction, Undo và giao diện Ribbon `HTL TOOL`. |
| **TypeScript MCP Server** (`packages/mcp-server`) | Triển khai đầy đủ đặc tả Model Context Protocol (`@modelcontextprotocol/sdk`) qua cả `stdio` và `Streamable HTTP`. | Tương thích 100% với Antigravity, Claude, ChatGPT, Cursor, VS Code; dễ mở rộng Tool/Resource/Prompt và kiểm thử tự động không cần mở Revit. |

---

## 2. Cơ chế an toàn luồng (Revit Single-Threaded API)

Autodesk Revit yêu cầu **mọi lệnh đọc/ghi Revit API phải chạy trên luồng UI chính**. Nếu gọi trực tiếp từ luồng socket sẽ gây crash hoặc `InvalidOperationException`.

Luồng xử lý trong `packages/revit-addin`:
1. `TcpBridgeServer` lắng nghe trên `127.0.0.1:48884` ở luồng nền (async `TcpListener`), giao tiếp bằng **Newline-Delimited JSON-RPC 2.0 (NDJSON)**.
2. Khi nhận request, `TcpBridgeServer` kiểm tra `AuthToken` (nếu có cấu hình) rồi đẩy hàm thực thi vào `RevitEventDispatcher`.
3. `RevitEventDispatcher` đưa tác vụ vào `ConcurrentQueue<WorkItem>` kèm `TaskCompletionSource<object?>` và gọi `ExternalEvent.Raise()`.
4. Ngay khi Revit rảnh trên luồng UI chính, Revit gọi `IExternalEventHandler.Execute(UIApplication app)`, thực thi handler từ `CommandRouter` bên trong `Transaction` có tên rõ ràng (hỗ trợ **Ctrl+Z**), rồi trả kết quả JSON về cho luồng TCP.
5. Nếu hộp thoại modal của Revit đang mở quá `timeoutMs` (mặc định 60 giây), cầu nối trả lỗi timeout rõ ràng mà không treo Revit.

---

## 3. Tương thích đa phiên bản Revit 2022–2026

File `packages/revit-addin/RevitMCP.Addin.csproj` dùng thuộc tính MSBuild `-p:RevitVersion=2026` (mặc định `2026`):

- **Revit 2022–2024**: biên dịch với `net48` + `Nice3point.Revit.Api.RevitAPI` tương ứng (`2022.1.80`, `2023.1.90`, `2024.3.60`).
- **Revit 2025–2026**: biên dịch với `net8.0-windows` + `Nice3point.Revit.Api.RevitAPI` (`2025.4.60`, `2026.4.10`).
- **`RevitCompat.cs`** xử lý các thay đổi API phá vỡ tương thích:
  - `ElementId.IntegerValue` (2022–2023) ↔ `ElementId.Value` (`long`, 2024–2026) qua `#if REVIT2024_OR_GREATER`.
  - Chuẩn hóa đơn vị đầu vào/đầu ra theo **milimét (`mm`)**, **mét vuông (`m²`)**, **độ (`degrees`)** sử dụng `UnitUtils.ConvertToInternalUnits` / `UnitUtils.ConvertFromInternalUnits` với `UnitTypeId`.

---

## 4. Mô hình bảo mật

1. **Chỉ lắng nghe cục bộ (`127.0.0.1`)**: Add-in không mở cổng ra mạng LAN/Internet.
2. **Auth Token tùy chọn**: Có thể đặt `AuthToken` trong **Bảng Điều Khiển & Log** (lưu tại `%APPDATA%\RevitMCP\settings.json`) và Bearer Token cho chế độ HTTP.
3. **C# Script động (`revit_execute_csharp`) mặc định TẮT**:
   - Người dùng phải chủ động bật trong Ribbon (`HTL TOOL → AI Bridge (MCP) → Cho phép C# Script`).
   - Khi bật, mặc định Revit vẫn hiển thị **`TaskDialog` xem trước mã nguồn** để người dùng bấm **Yes / No** trước mỗi lần chạy.
4. **Xác nhận thao tác xóa tùy chọn**: Có thể bật `ConfirmDestructiveActions` để Revit hỏi lại trước khi AI xóa đối tượng.
5. **Nhật ký kiểm toán (`BridgeLogger`)**: Ghi lại mọi lệnh AI cả trên cửa sổ Log trực tiếp và tại `%APPDATA%\RevitMCP\logs\bridge.log`.

---

## 5. Mở rộng trực tiếp từ bộ công cụ HTL TOOL

`RevitMCP.Addin.App` công khai thuộc tính tĩnh `App.Router` (`CommandRouter`). Bất kỳ Add-in nào khác trong hệ sinh thái **HTL TOOL** (ví dụ `Revit2026RampPlugin` hoặc các module mới bạn đang nghiên cứu) đều có thể đăng ký thêm lệnh MCP tùy biến mà không cần sửa lõi cầu nối:

```csharp
// Trong HTL TOOL module của bạn:
RevitMCP.Addin.App.Router?.Register("htl_create_ramp", ctx =>
{
    var doc = ctx.RequireDocument();
    // Gọi trực tiếp RevitSlabShapeRampBuilder / Revit2DRampDrawer của HTL TOOL!
    return new { ok = true };
});
```

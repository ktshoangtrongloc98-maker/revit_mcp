# Danh mục công cụ MCP (Tools, Resources & Prompts Reference)

> **Quy ước đơn vị thống nhất:** Mọi tọa độ `(x, y, z)`, chiều dài, cao độ, độ dày đều dùng **milimét (`mm`)**; diện tích dùng **`m²`**; thể tích dùng **`m³`**; góc xoay dùng **độ (`degrees`)**.

---

## MCP Tools (39 công cụ)

### 1. Kết nối, Thông tin Dự án & Truy vấn (10 công cụ)
| Tool | Mô tả |
|---|---|
| `revit_ping` | Kiểm tra kết nối, phiên bản Revit, tên dự án và cờ bảo mật |
| `revit_get_document_info` | Lấy Project Info, đơn vị, Active View (kèm **View Range mm**), số lượng Level/Grid/View/Sheet/Warning |
| `revit_list_levels` | Liệt kê toàn bộ Level theo cao độ (mm) |
| `revit_list_grids` | Liệt kê toàn bộ trục Grid (tọa độ đầu/cuối mm, cong/thẳng) |
| `revit_list_categories` | Liệt kê các Category kèm số lượng đối tượng |
| `revit_list_family_types` | Liệt kê Family & Type đang load trong dự án (lọc theo category/từ khóa) |
| `revit_query_elements` | Lọc đối tượng theo category, family, type, level, view hoặc điều kiện parameter |
| `revit_get_element_details` | Xem chi tiết đối tượng theo ID (tọa độ, BoundingBox mm, toàn bộ instance & type parameters) |
| `revit_get_selected_elements` | Lấy danh sách đối tượng người dùng đang chọn trên màn hình Revit |
| `revit_select_elements` | Chọn đối tượng trên Revit UI và tùy chọn Zoom to Fit |

### 2. Thông số, Bảng thống kê & Kiểm tra lỗi (6 công cụ)
| Tool | Mô tả |
|---|---|
| `revit_get_parameters` | Đọc các parameter (instance & type) của một đối tượng |
| `revit_set_parameters` | Cập nhật hàng loạt parameter trên nhiều đối tượng trong 1 Transaction |
| `revit_list_schedules` | Liệt kê tất cả các bảng thống kê (ViewSchedule) |
| `revit_get_schedule_data` | Trích xuất dữ liệu tiêu đề & các dòng của bảng thống kê (BOM/khối lượng) |
| `revit_list_rooms` | Liệt kê toàn bộ Room kèm số phòng, tên, tầng, diện tích (m²), chu vi, trạng thái kín |
| `revit_get_warnings` | Tổng hợp toàn bộ Warnings trong mô hình theo nhóm lỗi + ID đối tượng |

### 3. Vẽ & Dựng hình trực tiếp (10 công cụ)
| Tool | Mô tả |
|---|---|
| `revit_create_level` | Tạo tầng (Level) mới theo cao độ mm và tự tạo Floor Plan |
| `revit_create_grid` | Tạo hàng loạt trục Grid thẳng hoặc cong |
| `revit_create_wall` | Tạo hàng loạt tường thẳng hoặc cong (chọn WallType, Level, chiều cao mm, kết cấu) |
| `revit_create_floor` | Tạo sàn (Floor) từ đa giác khép kín các điểm XY (mm) |
| `revit_create_column` | Đặt hàng loạt cột kết cấu / kiến trúc tại tọa độ XY (mm) |
| `revit_create_beam` | Tạo hàng loạt dầm kết cấu (Structural Framing) giữa 2 điểm XYZ (mm) |
| `revit_place_hosted_family` | Đặt Cửa đi, Cửa sổ hoặc Family bám tường/sàn lên đối tượng host (`hostElementId`) |
| `revit_place_family_instance` | Đặt Family độc lập (nội thất, thiết bị vệ sinh, đèn, thiết bị cơ điện...) |
| `revit_create_room` | Tạo Room bên trong vùng tường kín tại điểm XY (mm) |
| `revit_create_model_lines` | Vẽ Model Lines 3D trên cao độ tầng chỉ định |

### 4. Chỉnh sửa đối tượng (4 công cụ)
| Tool | Mô tả |
|---|---|
| `revit_move_elements` | Di chuyển đối tượng theo vector `(dxMm, dyMm, dzMm)` |
| `revit_rotate_elements` | Xoay đối tượng quanh trục Z tại điểm tâm (mm) theo góc độ |
| `revit_copy_elements` | Sao chép hoặc nhân bản mảng tuyến tính (`count` bản sao) |
| `revit_delete_elements` | Xóa đối tượng theo ID (có Transaction hoàn tác & tùy chọn hộp thoại xác nhận) |

### 5. Triển khai bản vẽ, View/Sheet & Hiển thị (8 công cụ)
| Tool | Mô tả |
|---|---|
| `revit_list_views` | Liệt kê Views kèm tỷ lệ và **View Range (mm)** cho Plan Views |
| `revit_create_view` | Tạo mới FloorPlan, CeilingPlan, 3D View hoặc Section View |
| `revit_list_sheets` | Liệt kê tất cả bản vẽ (Sheets) và các Viewport đang đặt trên đó |
| `revit_create_sheet` | Tạo bản vẽ mới theo số hiệu, tên bản vẽ và khung tên Title Block |
| `revit_place_viewport` | Đặt View lên bản vẽ tại tọa độ giấy `(x, y)` mm |
| `revit_create_annotation` | Tạo ghi chú `text_note`, đường `detail_line`, `tag` đối tượng hoặc kích thước `dimension` |
| `revit_override_graphics` | Tô màu RGB, chỉnh độ trong suốt, Halftone, ẩn/hiện/cô lập tạm hoặc reset hiển thị |
| `revit_export_view_image` | Xuất ảnh PNG của View và trả trực tiếp ảnh cho AI đa phương thức kiểm tra trực quan |

### 6. Mở rộng nâng cao (1 công cụ)
| Tool | Mô tả |
|---|---|
| `revit_execute_csharp` | Biên dịch và chạy mã C# Revit API động bằng Roslyn (mặc định TẮT, bật trong Ribbon `HTL TOOL → AI Bridge (MCP)` + xác nhận an toàn) |

---

## MCP Resources (4 tài nguyên trực tiếp)
- `revit://document/summary` — Tổng quan dự án đang mở
- `revit://document/levels` — Danh sách tầng (mm)
- `revit://document/views` — Danh sách Views & View Range
- `revit://document/warnings` — Danh sách Warnings kiểm tra mô hình

## MCP Prompts (3 quy trình mẫu)
- `revit-model-audit` — Kiểm tra chất lượng BIM tổng thể
- `revit-create-simple-building` — Quy trình mẫu dựng khung nhà hoàn chỉnh
- `revit-htl-tool-assistant` — Trợ lý chuyên biệt nghiên cứu và kiểm thử **HTL TOOL trên Revit 2026**

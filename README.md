# PonyStudio for Windows (Windows 11)

Phần mềm quản lý & chỉnh sửa hình ảnh bệnh nhân chỉnh nha dành cho **Windows 11**, chuyển thể đầy đủ tính năng từ **PonyStudio bản Mac (v2.2)** lấy cảm hứng từ **ACDSee Photo Studio 11**.

## Tính năng chính
- **4 chế độ làm việc**: `Manage` (Quản lý & duyệt ảnh), `View` (Xem ảnh lớn), `Compare` (So sánh 50/50 + Sync Zoom & Pan), `Develop` (Chỉnh sửa y khoa không phá hủy).
- **Sắp xếp thủ công bền vững (Custom Sort)**: Kéo-thả 1 hoặc nhiều ảnh cùng lúc, hiện vạch đỏ vị trí chèn, lưu vĩnh viễn theo từng thư mục bệnh nhân.
- **Nhãn ca bệnh (Case Tags)**: 10 nhãn chỉnh nha mặc định, thêm/sửa/xóa nhãn, lọc kết hợp **VÀ** bằng `Ctrl+Click`, tìm kiếm tiếng Việt không dấu thông minh.
- **Chỉnh sửa y khoa trung thực & An toàn 100% ảnh gốc**:
  - Xoay/Lật, Cân thẳng góc `-45°..+45°` không góc đen, Crop mượt (8 nút vàng + lưới `8×6`), Perspective.
  - White Balance kiểu ACDSee (bút chấm điểm trắng hiện ô màu + RGB chạy theo con trỏ, 8 Preset, Temperature/Tint/Strength).
  - Ánh sáng trung thực (Exposure, **Highlight Recovery** cứu lóa flash trên răng/mắc cài, Brightness, Contrast, Shadows, Highlights).
  - **Color EQ 8 kênh** xử lý bằng 3D LUT `32×32×32`.
  - Luôn sao lưu ảnh gốc vào thư mục ẩn `.PonyStudio_Originals` (và đọc/khôi phục cả `[Originals]` của ACDSee), giữ nguyên EXIF ngày chụp gốc, xóa ảnh chỉ chuyển vào **Recycle Bin**.

## Phím tắt (giống bản Mac)
| Thao tác | Phím tắt |
| :--- | :--- |
| Chuyển chế độ Manage / View / Compare / Develop | `Ctrl+1` – `Ctrl+4` |
| Mở ảnh sang View / Quay về Manage | `Enter` / `Esc` |
| Xoay phải / Xoay trái 90° | `Ctrl+R` / `Ctrl+L` |
| Lật ngang | `Ctrl+H` |
| So sánh 2 ảnh (Compare) | `Ctrl+Shift+C` |
| Chép / Dán ảnh | `Ctrl+C` / `Ctrl+V` |
| Đưa ảnh vào Thùng rác | `Delete` |
| Làm mới thư mục | `F5` |
| Lọc nhiều nhãn ca bệnh (VÀ) | `Ctrl+Click` |

## Cách tải file `PonyStudio.exe` từ GitHub Actions
1. Mở trang GitHub repository `PonyStudio-Windows`.
2. Bấm vào tab **Actions** ở thanh menu trên cùng.
3. Chọn lần chạy **Build PonyStudio Windows (.exe)** mới nhất có dấu tích xanh ✓.
4. Kéo xuống mục **Artifacts** và bấm vào **`PonyStudio-Windows-x64`** để tải về file `.zip`.
5. Giải nén ra file **`PonyStudio.exe`** duy nhất — mang sang máy Windows 11 và nhấp đúp mở dùng ngay (không cần cài thêm bất kỳ phần mềm phụ nào).

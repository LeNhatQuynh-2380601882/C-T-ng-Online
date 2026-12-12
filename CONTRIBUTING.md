# Quy ước đóng góp mã nguồn (CONTRIBUTING)

Tài liệu quy ước làm việc với Git, nhánh, commit và Pull Request cho dự án **Cờ Tướng Online** (MAN104 — SpaceX Team, Jira `CT-14`).

## 1. Chiến lược nhánh (Branching)

| Nhánh | Mục đích | Quy tắc |
|---|---|---|
| `main` | Mã nguồn ổn định để demo/phát hành | **Được bảo vệ**: cấm push trực tiếp, bắt buộc tạo Pull Request và có ít nhất **1 approve** |
| `develop` | Nhánh tích hợp chính trong từng Sprint | Các nhánh tính năng/sửa lỗi merge vào `develop` qua PR |
| `feature/CT-xx-ten-ngan` | Phát triển tính năng mới theo Story/Sub-task Jira | Tạo từ `develop`, ví dụ: `feature/CT-29-luat-quan-si` |
| `fix/CT-xx-ten-ngan` | Sửa lỗi | Tạo từ `develop`, ví dụ: `fix/CT-46-dong-bo-nuoc-di` |
| `docs/CT-xx-ten-ngan` | Cập nhật tài liệu, cấu hình | Tạo từ `develop`, ví dụ: `docs/CT-75-contributing` |

## 2. Quy ước Commit Message

Mọi commit **bắt buộc** bắt đầu bằng mã issue Jira (`CT-xx:`) để app **GitHub for Jira** tự động liên kết commit vào đúng task:

```text
CT-xx: mô tả ngắn gọn việc đã làm
```

Ví dụ:
- `CT-29: thêm luật đi chéo trong cung cho quân Sĩ`
- `CT-50: thêm API POST /api/saved-games lưu thế cờ FEN`
- `CT-75: bổ sung quy ước Git và PR trong CONTRIBUTING.md`

## 3. Quy trình tạo Pull Request & Review chéo

1. Kéo code mới nhất từ `develop` trước khi tạo nhánh:
   ```bash
   git checkout develop
   git pull origin develop
   git checkout -b feature/CT-xx-ten-ngan
   ```
2. Commit theo đúng quy ước `CT-xx: mô tả` và push nhánh lên GitHub:
   ```bash
   git push -u origin feature/CT-xx-ten-ngan
   ```
3. Mở **Pull Request** từ nhánh của bạn vào `develop` (cuối Sprint tạo PR từ `develop` vào `main`).
4. Đặt tiêu đề PR bắt đầu bằng mã Jira (ví dụ: `CT-29: Luật đi quân Sĩ`) và điền đầy đủ **PR Template**.
5. Gán **Reviewer** theo phân công review chéo của nhóm:
   - Luật cờ (`CoTuong.Engine`): **Huy** review chéo.
   - Backend API / Lưu & Load (`CoTuong.Api`, `CoTuong.Data`): **Đạt** / **Phúc** / **Huy** review chéo.
   - Frontend (`CoTuong.Web`): **Long** review chéo.
6. Chỉ merge sau khi có ít nhất **1 approve** và build/test đạt yêu cầu (CI xanh).

## 4. Quy tắc phụ thuộc kiến trúc (theo CT-18 & ADR-001)

- `CoTuong.Engine` không phụ thuộc vào Web hay CSDL (dễ viết xUnit test độc lập).
- `CoTuong.Data` không tham chiếu `CoTuong.Engine` (lưu thế cờ bằng chuỗi FEN).
- `CoTuong.Api` (Controller/Hub) chỉ gọi Service; Service gọi Engine và DbContext.
- `CoTuong.Web` chỉ giao tiếp với `CoTuong.Api` qua REST và SignalR.

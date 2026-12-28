# CoTuong.Web

Từ thư mục `client`, chạy `npm ci` để cài thư viện theo lockfile, sau đó chạy `npm run dev` và mở địa chỉ Vite hiển thị. Dùng `npm run build` để tạo bản phát hành trong `dist/`.

## Phạm vi CT-98

Trang chính mở `demo.html`. Dùng thanh điều hướng để xem Trang chủ, Phòng chơi, Ván cờ và Ván đã lưu. Trong Phòng chơi, nhập mã rồi nhấn **Vào phòng** hoặc Enter để mở trang giữ chỗ Ván cờ. Mã phòng không được lưu hay gửi đi.

## Cấu trúc

- `src/main.jsx` khởi động React. `src/App.jsx` điều hướng theo phần sau dấu # trong URL.
- `src/pages/` chứa các trang giao diện.
- `src/components/` dành cho thành phần dùng chung.
- `src/services/api/` và `src/services/signalr/` dành cho Axios và SignalR.
- `src/features/video/` dành cho WebRTC.

Ứng dụng chưa có bàn cờ, luật chơi hay kết nối máy chủ. Tệp Socket.IO cũ `app.js` không được tải.

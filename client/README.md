# CoTuong.Web

Từ thư mục `client`, chạy `npm ci` để cài thư viện theo lockfile, sau đó chạy `npm run dev` và mở địa chỉ Vite hiển thị. Dùng `npm run build` để tạo bản phát hành trong `dist/`.

## Phạm vi CT-98

Sau khi đăng nhập, ứng dụng mở Phòng chơi. Dùng thanh điều hướng để xem Trang chủ, Phòng chơi, Ván cờ và Ván đã lưu. Trong Phòng chơi, nhập mã rồi nhấn **Vào phòng** hoặc Enter để mở trang giữ chỗ Ván cờ. Mã phòng không được lưu hay gửi đi.

## Cấu trúc

- `src/main.jsx` khởi động React. `src/App.jsx` điều hướng theo phần sau dấu # trong URL.
- `src/pages/` chứa các trang giao diện.
- `src/components/` dành cho thành phần dùng chung.
- `src/services/api/` và `src/services/signalr/` dành cho Axios và SignalR.
- `src/features/video/` dành cho WebRTC.

Phòng chơi hiện là bản xem thử. Tệp Socket.IO cũ `app.js` không được tải.

## SPAC-10

Vite chuyển tiếp /api đến http://localhost:5227. Frontend gọi POST /api/auth/register, verify-otp và login. Khi API chưa cấp JWT, tải lại trang sẽ yêu cầu đăng nhập lại. Ảnh đại diện dùng liên kết HTTPS.

Các API dự kiến trong /api/auth/ gồm resend-otp (username), forgot-password (email) và reset-password (email, otp, password, confirmPassword). Việc gửi email, giới hạn số lần nhập và thời gian gửi lại cần được thực thi tại máy chủ.

Để xem giao diện độc lập khi chạy npm run dev, thêm /?preview vào địa chỉ Vite. Chế độ này chỉ dùng dữ liệu giả, không gọi API. Dùng mã 123456, tên inactive để xem lỗi chưa kích hoạt hoặc tên bất kỳ khác để vào sảnh. Mật khẩu đăng nhập mẫu chỉ cần không trống.

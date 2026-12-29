# CoTuong.Web

Từ thư mục `client`, chạy `npm ci` để cài thư viện theo lockfile, sau đó chạy `npm run dev` và mở địa chỉ Vite hiển thị. Dùng `npm run build` để tạo bản phát hành trong `dist/`.

## Phạm vi CT-98

Sau khi đăng nhập, ứng dụng mở Phòng chơi. Dùng thanh điều hướng để xem Trang chủ, Phòng chơi, Ván cờ và Ván đã lưu. Dùng ô tìm kiếm để lọc tên phòng hoặc nhập mã 6 ký tự rồi chọn **Vào bằng mã**.

## Cấu trúc

- `src/main.jsx` khởi động React. `src/App.jsx` điều hướng theo phần sau dấu # trong URL.
- `src/pages/` chứa các trang giao diện.
- `src/components/` dành cho thành phần dùng chung.
- `src/services/api/` và `src/services/signalr/` dành cho Axios và SignalR.
- `src/features/video/` dành cho WebRTC.

Phòng chơi dùng API thật trừ khi bật chế độ xem thử. Tệp Socket.IO cũ `app.js` không được tải.

## SPAC-10

Vite chuyển tiếp /api đến http://localhost:5227. Frontend gọi POST /api/auth/register, verify-otp và login. Khi API chưa cấp JWT, tải lại trang sẽ yêu cầu đăng nhập lại. Ảnh đại diện dùng liên kết HTTPS.

Các API dự kiến trong /api/auth/ gồm resend-otp (username), forgot-password (email) và reset-password (email, otp, password, confirmPassword). Việc gửi email, giới hạn số lần nhập và thời gian gửi lại cần được thực thi tại máy chủ.

Để xem giao diện độc lập khi chạy npm run dev, thêm /?preview vào địa chỉ Vite. Chế độ này chỉ dùng dữ liệu giả, không gọi API. Dùng mã 123456, tên inactive để xem lỗi chưa kích hoạt hoặc tên bất kỳ khác để vào sảnh. Mật khẩu đăng nhập mẫu chỉ cần không trống.

## FR-02 và FR-03

Vite chuyển tiếp /hubs đến API cổng 5227, bao gồm WebSocket. SignalR báo thay đổi thành viên nhóm sảnh và phòng để tải lại dữ liệu. Client cũng kiểm tra mỗi 4 giây vì máy chủ chưa phát sự kiện riêng cho thay đổi trạng thái, tạo phòng hay lời mời. API liệt kê tối đa 50 phòng công khai còn chỗ. Phòng riêng truy cập bằng mã, link hoặc lời mời.

Mở /?preview ở hai tab cùng trình duyệt, đăng nhập bằng hai tên khác nhau. Tạo phòng ở tab đầu, sau đó chọn Mời bạn trực tuyến hoặc dùng mã phòng ở tab thứ hai. Dữ liệu phòng thử dùng localStorage, chỉ nhập mật khẩu giả. Danh sách trực tuyến dùng BroadcastChannel nên chỉ thấy người chơi cùng trình duyệt và cùng origin. Khi kết nối API thật có thể mời người chơi khác bằng ID. Sau khi cả hai sẵn sàng, chủ phòng có thể bắt đầu ván. Giao diện bàn cờ chưa được tích hợp.

Kiểm thử mô phỏng từ thư mục client bằng node src/roomPreview.test.js.

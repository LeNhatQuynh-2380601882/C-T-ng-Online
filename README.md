# Hệ Thống Cờ Tướng Online (Real-time Xiangqi)

Dự án mô phỏng hệ thống Cờ Tướng Online thời gian thực sử dụng WebSocket.

## Cấu trúc dự án
- `/server`: Node.js + Express + Socket.io (Quản lý phòng, đồng bộ nước đi, kiểm tra luật).
- `/client`: Giao diện bàn cờ 9x10 tương tác trực tiếp.

## Hướng dẫn chạy Local
1. Mở terminal tại thư mục `server`:
   ```bash
   npm install
   npm start
   ```
2. Mở file `client/index.html` trên trình duyệt (mở 2 tab để test 2 người chơi).

# Yêu cầu bắt buộc: Video Call cô lập theo phòng & Hỗ trợ đa thiết bị

> Liên kết Jira: `SPAC-12` (`FR-06`), `SPAC-46`, `SPAC-47`, `SPAC-48`

## 1. Phạm vi & Yêu cầu bắt buộc
1. **Gọi Video cô lập theo từng phòng (`room-{roomId}`):**
   - Mỗi phòng chơi là một kênh signaling độc lập (`SignalR Group: room-{roomId}`).
   - Khi có nhiều phòng đang chơi song song (ví dụ Phòng A và Phòng B), cuộc gọi video của Phòng A chỉ truyền tín hiệu và media trong Phòng A; cuộc gọi của Phòng B chỉ truyền trong Phòng B.
   - Tuyệt đối không gửi nhầm Offer/Answer/ICE Candidate hay thông báo cuộc gọi sang phòng khác.
2. **Hỗ trợ 1 người dùng dùng 2 thiết bị trong cùng phòng (Multi-device per Room):**
   - Nếu 1 tài khoản (`userId`) đăng nhập trên **2 thiết bị trở lên** (ví dụ Laptop + Điện thoại) và cùng vào 1 phòng `roomId`, **tất cả các thiết bị đó đều được tính là thành viên của đúng phòng đó**.
   - Signaling WebRTC phải định danh peer theo cặp `(roomId, connectionId)` (hoặc `peerId` riêng cho từng kết nối thiết bị) thay vì chỉ theo `userId`, để:
     - Không làm mất/đá kết nối khi 1 user mở 2 thiết bị trong cùng phòng.
     - Các thiết bị thuộc cùng phòng đều nhận đúng trạng thái cuộc gọi của phòng đó và vẫn hoàn toàn cô lập với các phòng khác.
3. **Không làm gián đoạn ván cờ:**
   - Bật/tắt camera, bật/tắt micro, từ chối hoặc kết thúc cuộc gọi video không ảnh hưởng đến trạng thái bàn cờ đang thi đấu.

## 2. Gợi ý triển khai kỹ thuật
- **Backend (`CoTuong.Api` — `ChatHub`, `SPAC-47`):**
  - Quản lý danh sách kết nối theo `roomId -> HashSet<ConnectionInfo(ConnectionId, UserId, DeviceLabel)>`.
  - Mọi method signaling (`JoinVideoRoom`, `SendOffer`, `SendAnswer`, `SendIceCandidate`, `EndCall`) bắt buộc kiểm tra `Context.ConnectionId` đang thuộc đúng `roomId` trước khi chuyển tiếp tới `targetConnectionId` hoặc `Clients.OthersInGroup($"room-{roomId}")`.
  - Khi 1 thiết bị disconnect (`OnDisconnectedAsync`), chỉ gỡ đúng `ConnectionId` đó khỏi phòng; thiết bị còn lại của user trong cùng phòng vẫn hoạt động bình thường.
- **Frontend (`CoTuong.Web` — `SPAC-48`):**
  - Mỗi kết nối/tab giữ `RTCPeerConnection` riêng theo `targetConnectionId` (mesh P2P nhỏ trong phạm vi 1 phòng).
  - Rời phòng hoặc kết thúc cuộc gọi sẽ đóng toàn bộ `RTCPeerConnection` và dừng local camera/mic tracks của phòng đó.

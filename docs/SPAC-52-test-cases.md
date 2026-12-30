# SPAC-52: Test case luồng Đăng ký / Đăng nhập / Quên mật khẩu / Phòng chơi

| # | Luồng | Bước | Kỳ vọng | Kết quả |
|---|---|---|---|---|
| TC01 | Đăng ký | username "ab" (ngắn) | 400 | |
| TC02 | Đăng ký | password "weak" | 400 | |
| TC03 | Đăng ký | confirm ≠ password | 400 | |
| TC04 | Đăng ký | không acceptTerms | 400 | |
| TC05 | Đăng ký | email trùng | 409 | |
| TC06 | Đăng ký | hợp lệ | 200 + otpPreview | |
| TC07 | OTP | nhập sai 5 lần | 400 "qua 5 lan" | |
| TC08 | OTP | nhập đúng | 200 + IsVerified | |
| TC09 | Đăng nhập | user chưa verify | 403 | |
| TC10 | Đăng nhập | sai password | 401 | |
| TC11 | Đăng nhập | đúng | 200 | |
| TC12 | Quên mk | gửi OTP | 200 + otpPreview | |
| TC13 | Quên mk | reset đúng OTP | 200 | |
| TC14 | Đổi mk | old sai | 401 | |
| TC15 | Đổi mk | new yếu | 400 | |
| TC16 | Đổi mk | đúng | 200 | |
| TC17 | Hồ sơ | email trùng | 409 | |
| TC18 | Hồ sơ | update hợp lệ | 200 | |
| TC19 | Đăng xuất | | 200 | |
| TC20 | Tạo phòng | tên "ab" | 400 | |
| TC21 | Tạo phòng | riêng thiếu mk | 400 | |
| TC22 | Tạo phòng | hợp lệ | 201 + code | |
| TC23 | Danh sách | GET /api/rooms | 200, chỉ công khai trống | |
| TC24 | Join | phòng đầy | 409 | |
| TC25 | Join | private sai mk | 401 | |
| TC26 | Ready→Start | cả 2 ready | PLAYING | |
| TC27 | Leave | host rời | guest lên host | |
| TC28 | Invite | user ở phòng khác | 400 | |
| TC29 | Invite | accept | join không cần mk | |
| TC30 | Cleanup | user chưa verify >24h | bị xóa (background) | |

## Cách chạy
Xem script `docs/SPAC-52-test.ps1`.
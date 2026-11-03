# ManageLogin Auth Server (Google Apps Script + Google Sheet)

Tài khoản đăng nhập app được quản lý bằng Google Sheet, theo mô hình của DPSpecial: Apps Script là endpoint,
Sheet là bảng quản trị. Không cần VPS hay database.

## Cách hoạt động

- Người dùng nhập tên đăng nhập + mật khẩu ở `LoginView`. Tab Owner/Member phải khớp cột `Role` của tài khoản.
- Server so mật khẩu (SHA-256 có muối, 1000 vòng; sheet **không lưu mật khẩu gốc**), kiểm tra trạng thái, hạn dùng,
  số máy tối đa, rồi trả **lease ký RSA-2048/SHA-256 hiệu lực 72 giờ** và credential riêng của máy (HMAC).
- App kiểm chữ ký bằng public key nhúng trong [LeaseCrypto.cs](../tools/login/action/LeaseCrypto.cs), lưu phiên vào
  `%LocalAppData%\ManageLogin\auth-state.dat` (mã hóa DPAPI) khi chọn "Remember me", và làm mới sau 24 giờ.
  Mất mạng vẫn dùng được tới khi lease hết hạn. Server từ chối rõ ràng (khóa, hết hạn, thu hồi máy) thì app xóa phiên ngay.
- Đăng nhập sai 5 lần thì khóa 15 phút.

## Sheet `Accounts` (5 cột)

| Username | PasswordHash | CreatedUtc | ExpiresUtc | IsActive |
| --- | --- | --- | --- | --- |

- `PasswordHash` dạng `salt$hash` (SHA-256 có muối); không lưu mật khẩu gốc, không sửa tay.
- `ExpiresUtc` để trống = không hết hạn. `IsActive` = `TRUE` mới đăng nhập được.
- Đăng ký từ app tạo dòng `IsActive = FALSE`; quản trị viên duyệt bằng menu **Kích hoạt / duyệt**.
- Đăng nhập sai 5 lần thì khóa 15 phút (đếm bằng cache của Apps Script, không tốn cột).
- Không còn bảng `Devices`, giới hạn số máy và vai trò Owner/Member: mọi tài khoản dùng chung một quyền.

## Cài đặt (làm 1 lần)

1. Tạo một Google Sheet trống (không chia sẻ cho người dùng), lấy ID trong URL (`.../d/<ID>/edit`).
2. Trong Sheet: **Extensions > Apps Script**, dán [google-apps-script/Code.gs](google-apps-script/Code.gs).
   Bật **Show "appsscript.json"** trong Project Settings và dán [appsscript.json](google-apps-script/appsscript.json).
3. **Project Settings > Script Properties**, thêm:

| Property | Giá trị |
| --- | --- |
| `AUTH_SHEET_ID` | ID của Google Sheet |
| `AUTH_PRIVATE_KEY` | Nội dung file `keys/private.pem` (gồm cả dòng BEGIN/END) |

4. Chạy hàm `setupSheets()` một lần (cấp quyền khi được hỏi) để tạo sheet `Accounts` và `Devices`.
5. **Deploy > New deployment > Web app**: *Execute as* = Me, *Who has access* = Anyone. Chép URL `/exec`.
6. Dán URL vào [auth.config.json](../auth.config.json) (hoặc đặt biến môi trường `MANAGELOGIN_AUTH_API_URL`):

```json
{ "endpoint": "https://script.google.com/macros/s/<DEPLOYMENT_ID>/exec" }
```

Sau mỗi lần sửa `Code.gs`, cập nhật deployment hiện có bằng phiên bản mới (giữ nguyên Deployment ID để URL không đổi).

## Khóa RSA

`keys/private.pem` chỉ nằm trên máy này và trong Script Properties (đã được `.gitignore` loại trừ). Hãy sao lưu nó:
mất private key thì mọi bản cài đã phát hành không xác thực được lease. Muốn đổi khóa: sinh RSA-2048 PKCS#8, dán vào
Script Properties và thay `ModulusBase64` trong `LeaseCrypto.cs`.

## Quản lý tài khoản

Dùng menu **ManageLogin Auth** trong Sheet:

- **Tạo tài khoản mới:** nhập username, tên hiển thị, Owner/Member, số ngày, số máy. Mật khẩu ngẫu nhiên hiện **một lần**.
- **Đặt lại mật khẩu / Khóa / Mở lại / Đặt số máy:** chọn dòng trong sheet `Accounts`.
- **Gia hạn:** sửa `ExpiresUtc` (giờ UTC).
- **Thu hồi / mở lại máy:** chọn dòng trong sheet `Devices`.

Thay đổi có hiệu lực ở lần xác nhận online kế tiếp, muộn nhất khi lease 72 giờ trên máy hết hạn.

## Lưu ý

- Mật khẩu được gửi tới Apps Script qua HTTPS; chỉ băm ở phía server.
- Apps Script/Google Sheet phù hợp quy mô nhỏ. Không chống được hoàn toàn việc dịch ngược app; quyền kiểm soát thực tế
  nằm ở ràng buộc máy, hạn dùng, chữ ký RSA và quyết định của server. Đừng đặt private key trong app.

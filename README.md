# ManageLogin

Ứng dụng desktop Windows (WPF, .NET 10) dùng để quản lý hồ sơ trình duyệt Chrome, proxy, tài khoản đăng nhập và một số công cụ nghiên cứu sản phẩm/xu hướng cho kinh doanh Merch (POD).

## Tính năng

| Mục | Mô tả | Quyền |
| --- | --- | --- |
| **Quản lý Profile** | Tạo, sửa, xóa hồ sơ Chrome. Mỗi profile có thư mục dữ liệu riêng, khởi chạy Chrome với proxy riêng (có relay SOCKS5 hỗ trợ xác thực), quản lý extension, nhật ký hoạt động. | Mọi user |
| **Quản lý nhóm** | Gom profile theo nhóm, lọc và thao tác hàng loạt. | Mọi user |
| **Giá vàng** | Theo dõi giá vàng trong nước (SJC, PNJ, BTMC) và giá thế giới (XAU/USD), lịch sử và biểu đồ. | Mọi user |
| **2FA** | Sinh mã TOTP 6 số từ secret key, tự làm mới theo chu kỳ 30 giây. | Owner |
| **Find Product** | Tìm sản phẩm trên Amazon và Etsy (nhúng WebView2), lọc theo điều kiện, dùng AI kiểm tra rủi ro IP. | Owner |
| **TikTok Keyword (US)** | Đọc hashtag thịnh hành ở Hoa Kỳ từ TikTok Creative Center, qua proxy đã cấu hình, phân tích bằng AI. | Owner |
| **POD Keyword (AI)** | Sinh và phân loại từ khóa POD bằng AI theo chính sách Merch, kèm mức rủi ro. | Owner |
| **Xoay proxy / IPv6 proxy / DCOM proxy** | Cấu hình các dịch vụ proxy dùng cho profile Chrome, kèm kiểm tra kết nối. | Trong module quản lý |
| **Cập nhật tự động** | Khi có bản mới, app bắt buộc cập nhật trước khi dùng. | Tất cả |

Quyền truy cập được server ký trong phiên đăng nhập quyết định (xem [tools/common/AccessControl.cs](tools/common/AccessControl.cs)): Owner dùng đủ tool, Member chỉ dùng các tool được cấp.

## Yêu cầu

- Windows 10 (build 19041) trở lên, x64.
- [.NET 10 SDK](https://dotnet.microsoft.com/download) để build từ mã nguồn.
- [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) (thường đã có sẵn trên Windows 10/11).
- Google Chrome đã cài (để khởi chạy profile).
- Chỉ khi cần đóng gói bộ cài: [Inno Setup 6](https://jrsoftware.org/isinfo.php) và [GitHub CLI](https://cli.github.com/) (`gh`) đã đăng nhập.

## Cấu trúc thư mục

```
ManageLogin/
├── App.xaml(.cs)            # Điểm khởi động: cập nhật -> đăng nhập -> màn hình quản lý
├── auth.config.json         # URL endpoint xác thực (Google Apps Script)
├── ManageLogin.csproj       # Project WPF; <Version> là phiên bản phát hành
├── app.ico / app.manifest
├── scripts/
│   └── release.ps1          # Build, đóng gói và (tùy chọn) phát hành GitHub Release
├── installer/
│   └── ManageLogin.iss      # Script Inno Setup
└── tools/                   # Mỗi tool là một thư mục độc lập
    ├── common/              # Phân quyền, toast, dialog và style dùng chung
    ├── login/               # Đăng nhập, lưu phiên (DPAPI), kiểm chữ ký lease RSA
    ├── manage/              # Quản lý profile, nhóm, proxy, extension, 2FA, nhật ký
    ├── findProduct/         # Find Product (Amazon/Etsy)
    ├── tikTok/              # TikTok Keyword (US)
    ├── pod/                 # POD Keyword (AI)
    ├── goldPrice/           # Giá vàng và lịch sử
    ├── reSearch/            # Phân tích xu hướng và sản phẩm, gọi AI
    └── update/              # Kiểm tra và tải bản cập nhật
```

Mỗi tool thường chia thành các lớp: `model/` (dữ liệu), `action/` (dịch vụ, gọi API, lưu trữ), `viewModel/` (MVVM với CommunityToolkit.Mvvm) và `view/` (XAML).

## Cài đặt và chạy

Clone repo, sau đó build và chạy:

```powershell
git clone <url-repo> ManageLogin
```

```powershell
cd ManageLogin
dotnet build
```

```powershell
dotnet run --project ManageLogin.csproj
```

Các gói NuGet được khôi phục tự động: `CommunityToolkit.Mvvm`, `Microsoft.Web.WebView2`, `ScottPlot.WPF`.

### Cấu hình

- **Endpoint xác thực:** sửa `endpoint` trong [auth.config.json](auth.config.json), hoặc đặt biến môi trường `MANAGELOGIN_AUTH_API_URL` (ưu tiên hơn file). Endpoint là Web App của Google Apps Script; cách dựng xem [auth-server/README.md](auth-server/README.md) (thư mục này không nằm trong git).
- **Thư mục dữ liệu WebView2:** app tự chuyển sang `%LocalAppData%\ManageLogin\WebView2`, vì thư mục cài đặt thường không có quyền ghi.
- **Dữ liệu cục bộ:**
  - Phiên đăng nhập: `%LocalAppData%\ManageLogin\auth-state.dat` (mã hóa DPAPI).
  - Hồ sơ và cài đặt: `%AppData%\ManageLogin\` (gồm `ChromeProfiles\`, cấu hình proxy, `ai-settings.json`, `gold-price\`).

### Đăng nhập

Tài khoản được quản lý trên Google Sheet (xem [auth-server/README.md](auth-server/README.md)). Sau khi đăng nhập, app nhận một lease ký RSA-2048 có hiệu lực 72 giờ, làm mới mỗi 24 giờ. Đăng nhập sai 5 lần sẽ bị khóa 15 phút.

## Phát hành

1. Tăng `<Version>` trong [ManageLogin.csproj](ManageLogin.csproj) (định dạng `x.y.z`). Script sẽ từ chối nếu tag `v<version>` đã tồn tại.
2. Chạy script phát hành:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\release.ps1 -Notes "Mô tả thay đổi"
```

Script sẽ publish bản self-contained win-x64 vào `installer\publish`, biên dịch bộ cài `installer\output\ManageLogin-Setup-<version>.exe`, và sinh `latest.json` kèm SHA-256.

Thêm `-Publish` để tạo GitHub Release `v<version>` và đính kèm hai file trên:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\release.ps1 -Notes "Mô tả thay đổi" -Publish
```

Các máy đang chạy sẽ đọc `latest.json` từ GitHub Release để kiểm tra bản mới.

## Lưu ý bảo mật

- Không commit các file sau (đã có trong `.gitignore`): `keys/private.pem`, thư mục `auth-server/`, `installer/publish/`, `installer/output/`, `*.user`.
- Khóa riêng RSA (`private.pem`) chỉ nằm trên máy quản trị và trong Script Properties của Apps Script. Mất khóa thì mọi bản đã phát hành không xác thực được lease. Hãy sao lưu an toàn.
- Public key nhúng trong [tools/login/action/LeaseCrypto.cs](tools/login/action/LeaseCrypto.cs) dùng để kiểm chữ ký lease. Không đặt private key vào app.
- API key của AI (Gemini, Anthropic) được nhập trong app và lưu cục bộ trong `ai-settings.json`. Không chia sẻ file này.
- Hiện mã nguồn còn chứa một số khóa/thông tin cố định (khóa API BTMC trong `tools/goldPrice/action/BtmcGoldSource.cs`, danh sách tài khoản mail mặc định trong `tools/manage/viewModel/ManageViewModel.cs`). Nên chuyển sang cấu hình cục bộ hoặc biến môi trường trước khi đưa repo ra ngoài nhóm.

#!/usr/bin/env bash
# Đóng gói ManageLogin thành ManageLogin.app cho macOS (chạy trên máy Mac có cài .NET 10 SDK).
#   ./build-mac.sh            -> tự chọn kiến trúc theo máy (Apple Silicon = arm64, Intel = x64)
#   ./build-mac.sh osx-x64    -> ép kiến trúc
# Kết quả: ../dist/ManageLogin.app (đã ký ad-hoc để macOS Apple Silicon cho phép chạy).
set -euo pipefail

cd "$(dirname "$0")"

RID="${1:-}"
if [ -z "$RID" ]; then
  if [ "$(uname -m)" = "arm64" ]; then RID="osx-arm64"; else RID="osx-x64"; fi
fi

APP_NAME="ManageLogin"
OUT_DIR="../dist"
APP_DIR="$OUT_DIR/$APP_NAME.app"
PUBLISH_DIR="$OUT_DIR/publish-$RID"

echo "==> Publish ($RID)"
rm -rf "$PUBLISH_DIR" "$APP_DIR"
dotnet publish ManageLoginMac.csproj -c Release -r "$RID" --self-contained -o "$PUBLISH_DIR"

echo "==> Tạo $APP_NAME.app"
mkdir -p "$APP_DIR/Contents/MacOS" "$APP_DIR/Contents/Resources"
cp -R "$PUBLISH_DIR/." "$APP_DIR/Contents/MacOS/"
chmod +x "$APP_DIR/Contents/MacOS/$APP_NAME"

# Icon: đổi ../app.ico -> AppIcon.icns bằng công cụ có sẵn của macOS (bỏ qua nếu lỗi, app vẫn chạy)
ICON_KEY=""
if [ -f ../app.ico ] && command -v sips >/dev/null && command -v iconutil >/dev/null; then
  ICONSET="$OUT_DIR/AppIcon.iconset"
  rm -rf "$ICONSET" && mkdir -p "$ICONSET"
  if sips -s format png ../app.ico --out "$ICONSET/base.png" >/dev/null 2>&1; then
    for size in 16 32 128 256 512; do
      sips -z $size $size "$ICONSET/base.png" --out "$ICONSET/icon_${size}x${size}.png" >/dev/null 2>&1 || true
      sips -z $((size*2)) $((size*2)) "$ICONSET/base.png" --out "$ICONSET/icon_${size}x${size}@2x.png" >/dev/null 2>&1 || true
    done
    rm -f "$ICONSET/base.png"
    if iconutil -c icns "$ICONSET" -o "$APP_DIR/Contents/Resources/AppIcon.icns" 2>/dev/null; then
      ICON_KEY="<key>CFBundleIconFile</key><string>AppIcon</string>"
    fi
  fi
  rm -rf "$ICONSET"
fi

cat > "$APP_DIR/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>Manage Login</string>
  <key>CFBundleDisplayName</key><string>Manage Login</string>
  <key>CFBundleIdentifier</key><string>com.formax.managelogin</string>
  <key>CFBundleExecutable</key><string>$APP_NAME</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>1.0</string>
  <key>CFBundleVersion</key><string>1</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>NSHighResolutionCapable</key><true/>
  $ICON_KEY
</dict>
</plist>
PLIST

echo "==> Ký ad-hoc (bắt buộc để chạy trên Apple Silicon)"
codesign --force --deep --sign - "$APP_DIR"

rm -rf "$PUBLISH_DIR"
echo
echo "Xong: $(cd "$OUT_DIR" && pwd)/$APP_NAME.app"
echo "Kéo vào /Applications. Lần đầu mở: chuột phải > Open (hoặc: xattr -cr ManageLogin.app nếu tải từ máy khác)."

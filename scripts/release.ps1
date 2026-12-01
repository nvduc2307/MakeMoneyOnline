# Phát hành một phiên bản ManageLogin:
#   1. Đọc <Version> trong ManageLogin.csproj
#   2. Publish Release (self-contained, win-x64) vào installer\publish
#   3. Biên dịch Inno Setup -> installer\output\ManageLogin-Setup-<ver>.exe
#   4. Tính SHA-256 và sinh installer\output\latest.json
#   5. Với -Publish: tạo GitHub Release v<ver> đính kèm .exe và latest.json (cần gh đã đăng nhập)
#
# Ví dụ:
#   powershell -ExecutionPolicy Bypass -File scripts\release.ps1 -Notes "Sửa lỗi tỷ giá"          # chỉ build
#   powershell -ExecutionPolicy Bypass -File scripts\release.ps1 -Notes "Sửa lỗi tỷ giá" -Publish # build + đẩy lên GitHub

param(
    [string]$Notes = "",
    [switch]$Publish
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$repo = "nvduc2307/MakeMoneyOnline"
$csproj = Join-Path $root "ManageLogin.csproj"
$iscc = Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe"

# 1. Phiên bản
$match = [regex]::Match((Get-Content $csproj -Raw), "<Version>([^<]+)</Version>")
if (-not $match.Success) { throw "Không tìm thấy <Version> trong ManageLogin.csproj" }
$version = $match.Groups[1].Value.Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Phiên bản '$version' phải dạng x.y.z" }
$tag = "v$version"
Write-Host "Phiên bản: $version (tag $tag)"

if (git tag -l $tag) { throw "Tag $tag đã tồn tại. Tăng <Version> trong ManageLogin.csproj trước khi phát hành." }
if (-not (Test-Path $iscc)) { throw "Chưa cài Inno Setup 6 (không thấy $iscc)" }

# 2. Publish
Write-Host "==> dotnet publish"
dotnet publish $csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o installer\publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish lỗi" }

# 3. Đóng gói
Write-Host "==> ISCC"
& $iscc "/DAppVersion=$version" installer\ManageLogin.iss
if ($LASTEXITCODE -ne 0) { throw "ISCC lỗi" }

$setup = Join-Path $root "installer\output\ManageLogin-Setup-$version.exe"
if (-not (Test-Path $setup)) { throw "Không thấy bộ cài $setup" }

# 4. Hash và manifest
$sha = (Get-FileHash -Algorithm SHA256 $setup).Hash.ToLowerInvariant()
$assetName = Split-Path -Leaf $setup
$manifest = [ordered]@{
    version = $version
    url     = "https://github.com/$repo/releases/download/$tag/$assetName"
    sha256  = $sha
    notes   = $Notes
}
$manifestPath = Join-Path $root "installer\output\latest.json"
# UTF-8 không BOM: System.Text.Json trên app không đọc được BOM
[IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json), (New-Object Text.UTF8Encoding $false))
Write-Host "Đã tạo $setup"
Write-Host "SHA-256: $sha"
Write-Host "Đã tạo $manifestPath"

# 5. GitHub Release
if (-not $Publish) {
    Write-Host "Chưa đẩy lên GitHub (thiếu -Publish). Xong."
    exit 0
}

Write-Host "==> gh release create $tag"
gh release create $tag $setup $manifestPath --repo $repo --title "ManageLogin $version" --notes $Notes
if ($LASTEXITCODE -ne 0) { throw "gh release create lỗi" }
Write-Host "Đã phát hành $tag"

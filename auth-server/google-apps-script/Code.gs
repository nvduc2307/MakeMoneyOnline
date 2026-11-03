// ManageLogin auth server: Google Apps Script + Google Sheet.
// Sheet "Accounts" có đúng 5 cột: Username | PasswordHash | CreatedUtc | ExpiresUtc | IsActive
// PasswordHash lưu dạng "salt$hash" (SHA-256 có muối), không bao giờ lưu mật khẩu gốc.

const ACCOUNT_SHEET = 'Accounts';
const PRODUCT = 'ManageLogin';
const LEASE_HOURS = 72;
const MAX_PENDING_ACCOUNTS = 200;
const MAX_FAILED_LOGINS = 5;
const LOCK_SECONDS = 15 * 60;
const HASH_ROUNDS = 1000;
const NO_EXPIRY_YEARS = 10;
const TIME_ZONE = 'Asia/Ho_Chi_Minh';
const DATE_FORMAT = 'yyyy-mm-dd hh:mm:ss';
const STORAGE_VERSION = '2';

const HEADERS = ['Username', 'PasswordHash', 'CreatedUtc', 'ExpiresUtc', 'IsActive'];

// ---------------------------------------------------------------- HTTP

function doGet() {
  try {
    ensureStorage_();
    if (!prop_('AUTH_PRIVATE_KEY')) {
      throw new Error('Missing Script Property: AUTH_PRIVATE_KEY');
    }
    return json_(true, 'READY', 'Auth server is ready.');
  } catch (error) {
    console.error(error && error.stack ? error.stack : error);
    return json_(false, 'CONFIG_ERROR', 'Máy chủ chưa được cấu hình đầy đủ.');
  }
}

function doPost(e) {
  try {
    if (!e || !e.postData || !e.postData.contents) {
      return json_(false, 'BAD_REQUEST', 'Yêu cầu không có nội dung.');
    }

    const request = JSON.parse(e.postData.contents);
    const action = String(request.action || '').trim().toLowerCase();
    const deviceHash = normalizeHash_(request.deviceHash);

    if (action !== 'login' && action !== 'validate' && action !== 'register') {
      return json_(false, 'BAD_ACTION', 'Thao tác không hợp lệ.');
    }
    if (!/^[A-F0-9]{16,64}$/.test(deviceHash)) {
      return json_(false, 'BAD_DEVICE', 'Mã thiết bị không hợp lệ.');
    }
    if (String(request.product || '').trim() !== PRODUCT) {
      return json_(false, 'BAD_PRODUCT', 'Sai sản phẩm.');
    }

    const lock = LockService.getScriptLock();
    lock.waitLock(10000);
    try {
      if (action === 'register') {
        return handleRegister_(request);
      }
      return action === 'login'
        ? handleLogin_(request, deviceHash)
        : handleValidate_(request, deviceHash);
    } finally {
      lock.releaseLock();
    }
  } catch (error) {
    console.error(error && error.stack ? error.stack : error);
    return json_(false, 'SERVER_ERROR', 'Máy chủ đang lỗi. Vui lòng thử lại sau.');
  }
}

// Đăng ký tự phục vụ: tạo dòng IsActive = FALSE, quản trị viên bật TRUE trong Sheet (menu "Kích hoạt") mới dùng được.
function handleRegister_(request) {
  ensureStorage_();
  const username = String(request.username || '').trim();
  const password = String(request.password || '');

  if (!/^[A-Za-z0-9][A-Za-z0-9._@-]{2,63}$/.test(username)) {
    return json_(false, 'BAD_USERNAME',
      'Tên đăng nhập gồm 3-64 ký tự (chữ, số, dấu . _ @ -), bắt đầu bằng chữ hoặc số.');
  }
  if (password.length < 8 || password.length > 128) {
    return json_(false, 'BAD_PASSWORD', 'Mật khẩu phải từ 8 đến 128 ký tự.');
  }

  const sheet = accountSheet_();
  const headers = headerMap_(sheet);
  if (findRow_(sheet, headers.Username, username) !== 0) {
    return json_(false, 'USERNAME_TAKEN', 'Tên đăng nhập đã tồn tại.');
  }
  if (countInactive_(sheet, headers) >= MAX_PENDING_ACCOUNTS) {
    return json_(false, 'BUSY', 'Hệ thống đang có quá nhiều yêu cầu chờ duyệt. Vui lòng thử lại sau.');
  }

  appendAccount_(sheet, headers, username, password, null, false);
  return json_(true, 'PENDING', 'Đăng ký thành công. Vui lòng chờ quản trị viên duyệt tài khoản.');
}

function handleLogin_(request, deviceHash) {
  ensureStorage_();
  const username = String(request.username || '').trim();
  const password = String(request.password || '');
  const invalid = json_(false, 'INVALID_CREDENTIALS', 'Tên đăng nhập hoặc mật khẩu không đúng.');
  if (!username || !password) {
    return invalid;
  }

  if (failedCount_(username) >= MAX_FAILED_LOGINS) {
    return json_(false, 'LOCKED', 'Đăng nhập sai quá nhiều lần. Vui lòng thử lại sau ít phút.');
  }

  const sheet = accountSheet_();
  const headers = headerMap_(sheet);
  const row = findRow_(sheet, headers.Username, username);
  if (row === 0) {
    addFailure_(username);
    return invalid;
  }

  const account = readAccount_(sheet, headers, row);
  if (!verifyPassword_(password, account.passwordHash)) {
    addFailure_(username);
    return invalid;
  }

  const rejection = checkAccount_(account, new Date());
  if (rejection) {
    return rejection;
  }

  CacheService.getScriptCache().remove(failKey_(username));
  return json_(true, 'OK', 'Đăng nhập thành công.',
    signedLease_(account, deviceHash, new Date()),
    createCredential_(account.username, deviceHash));
}

function handleValidate_(request, deviceHash) {
  ensureStorage_();
  const parsed = parseCredential_(String(request.credential || '').trim());
  if (!parsed || parsed.deviceHash !== deviceHash) {
    return json_(false, 'BAD_CREDENTIAL', 'Phiên đăng nhập không hợp lệ.');
  }

  const sheet = accountSheet_();
  const headers = headerMap_(sheet);
  const row = findRow_(sheet, headers.Username, parsed.username);
  if (row === 0) {
    return json_(false, 'NOT_FOUND', 'Không tìm thấy tài khoản.');
  }

  const now = new Date();
  const account = readAccount_(sheet, headers, row);
  const rejection = checkAccount_(account, now);
  if (rejection) {
    return rejection;
  }
  return json_(true, 'OK', 'Phiên hợp lệ.', signedLease_(account, deviceHash, now), '');
}

function checkAccount_(account, now) {
  if (!account.isActive) {
    return json_(false, 'INACTIVE', 'Tài khoản chưa được kích hoạt hoặc đã bị khóa.');
  }
  if (account.expiresUtc && account.expiresUtc.getTime() <= now.getTime()) {
    return json_(false, 'EXPIRED', 'Tài khoản đã hết hạn.');
  }
  return null;
}

// Đếm đăng nhập sai theo username bằng CacheService, không cần thêm cột trong Sheet.
function failKey_(username) {
  return 'fail:' + String(username).toLowerCase();
}

function failedCount_(username) {
  return Number(CacheService.getScriptCache().get(failKey_(username))) || 0;
}

function addFailure_(username) {
  CacheService.getScriptCache().put(
    failKey_(username), String(failedCount_(username) + 1), LOCK_SECONDS);
}

// ---------------------------------------------------------------- Password & signing

function hashPassword_(password, salt) {
  let value = salt + ':' + password;
  for (let i = 0; i < HASH_ROUNDS; i += 1) {
    value = hex_(Utilities.computeDigest(
      Utilities.DigestAlgorithm.SHA_256, salt + value, Utilities.Charset.UTF_8));
  }
  return value.toUpperCase();
}

function makePasswordHash_(password) {
  const salt = Utilities.getUuid().replace(/-/g, '').toUpperCase();
  return salt + '$' + hashPassword_(password, salt);
}

function verifyPassword_(password, stored) {
  const parts = String(stored || '').split('$');
  if (parts.length !== 2 || !parts[0] || !parts[1]) {
    return false;
  }
  return constantTimeEquals_(hashPassword_(password, parts[0]), parts[1].toUpperCase());
}

function hex_(bytes) {
  return bytes.map(function (b) {
    return ('0' + ((b + 256) % 256).toString(16)).slice(-2);
  }).join('');
}

function newPassword_() {
  const chars = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789';
  let result = '';
  for (let i = 0; i < 12; i += 1) {
    result += chars.charAt(Math.floor(Math.random() * chars.length));
  }
  return result;
}

function signedLease_(account, deviceHash, issued) {
  const noExpiry = new Date(issued.getTime() + NO_EXPIRY_YEARS * 365 * 86400000);
  const expires = account.expiresUtc || noExpiry;
  const leaseExpires = new Date(Math.min(
    expires.getTime(), issued.getTime() + LEASE_HOURS * 3600000));
  const payload = {
    schemaVersion: 1,
    accountId: account.username,
    username: account.username,
    displayName: account.username,
    role: 'Member',
    product: PRODUCT,
    deviceHash: deviceHash,
    issuedUtc: issued.toISOString(),
    expiresUtc: expires.toISOString(),
    leaseExpiresUtc: leaseExpires.toISOString(),
    status: 'Active',
    nonce: Utilities.getUuid().replace(/-/g, '')
  };
  const payloadJson = JSON.stringify(payload);
  const signature = Utilities.computeRsaSha256Signature(
    payloadJson, normalizePrivateKey_(prop_('AUTH_PRIVATE_KEY')), Utilities.Charset.UTF_8);
  return { payload: b64urlString_(payloadJson), signature: b64urlBytes_(signature) };
}

function createCredential_(username, deviceHash) {
  const payload = b64urlString_(JSON.stringify({
    version: 1, username: username, deviceHash: deviceHash
  }));
  return 'MLC.' + payload + '.' + credentialSignature_(payload);
}

function credentialSignature_(payload) {
  return b64urlBytes_(Utilities.computeHmacSha256Signature(
    payload, normalizePrivateKey_(prop_('AUTH_PRIVATE_KEY')), Utilities.Charset.UTF_8));
}

function parseCredential_(value) {
  try {
    const parts = value.split('.');
    if (parts.length !== 3 || parts[0] !== 'MLC') {
      return null;
    }
    if (!constantTimeEquals_(parts[2], credentialSignature_(parts[1]))) {
      return null;
    }
    const data = JSON.parse(b64urlDecodeString_(parts[1]));
    const username = String(data.username || '').trim();
    const deviceHash = normalizeHash_(data.deviceHash);
    if (Number(data.version) !== 1 || !username || !deviceHash) {
      return null;
    }
    return { username: username, deviceHash: deviceHash };
  } catch (error) {
    return null;
  }
}

function constantTimeEquals_(left, right) {
  const a = String(left || '');
  const b = String(right || '');
  let diff = a.length ^ b.length;
  const length = Math.max(a.length, b.length);
  for (let i = 0; i < length; i += 1) {
    diff |= (a.charCodeAt(i % Math.max(a.length, 1)) || 0) ^
      (b.charCodeAt(i % Math.max(b.length, 1)) || 0);
  }
  return diff === 0;
}

function normalizePrivateKey_(value) {
  const text = String(value || '').trim().replace(/\\r\\n|\\n|\\r/g, '\n');
  const match = text.match(/-----BEGIN PRIVATE KEY-----([\s\S]*?)-----END PRIVATE KEY-----/);
  if (!match) {
    return text;
  }
  const lines = match[1].replace(/\s+/g, '').match(/.{1,64}/g) || [];
  return '-----BEGIN PRIVATE KEY-----\n' + lines.join('\n') + '\n-----END PRIVATE KEY-----';
}

function b64urlString_(value) {
  return Utilities.base64EncodeWebSafe(value, Utilities.Charset.UTF_8).replace(/=+$/g, '');
}

function b64urlBytes_(value) {
  return Utilities.base64EncodeWebSafe(value).replace(/=+$/g, '');
}

function b64urlDecodeString_(value) {
  const encoded = String(value || '');
  const padding = (4 - (encoded.length % 4)) % 4;
  return Utilities.newBlob(
    Utilities.base64DecodeWebSafe(encoded + '='.repeat(padding))).getDataAsString('UTF-8');
}

// ---------------------------------------------------------------- Menu (quản trị trong Sheet)

function onOpen() {
  SpreadsheetApp.getUi()
    .createMenu('ManageLogin Auth')
    .addItem('Chuẩn bị sheet', 'setupSheets')
    .addSeparator()
    .addItem('Tạo tài khoản mới', 'createAccount')
    .addItem('Đặt lại mật khẩu (dòng đang chọn)', 'resetPassword')
    .addItem('Kích hoạt / duyệt (dòng đang chọn)', 'activateAccount')
    .addItem('Vô hiệu hóa (dòng đang chọn)', 'deactivateAccount')
    .addItem('Gia hạn thêm N ngày (dòng đang chọn)', 'extendAccount')
    .addToUi();
}

function setupSheets() {
  PropertiesService.getScriptProperties().deleteProperty('STORAGE_VERSION');
  ensureStorage_();
  SpreadsheetApp.getUi().alert('Đã chuẩn bị sheet Accounts (ngày hết hạn + hộp kiểm IsActive).');
}

function createAccount() {
  const ui = SpreadsheetApp.getUi();
  const username = ask_(ui, 'Tên đăng nhập:');
  if (!username) { return; }
  if (!/^[A-Za-z0-9][A-Za-z0-9._@-]{2,63}$/.test(username)) {
    ui.alert('Tên đăng nhập gồm 3-64 ký tự (chữ, số, . _ @ -), bắt đầu bằng chữ hoặc số.');
    return;
  }
  const days = Number(ask_(ui, 'Số ngày sử dụng (1-3650):'));
  if (!Number.isInteger(days) || days < 1 || days > 3650) {
    ui.alert('Số ngày phải là số nguyên từ 1 đến 3650.');
    return;
  }

  ensureStorage_();
  const sheet = accountSheet_();
  const headers = headerMap_(sheet);
  if (findRow_(sheet, headers.Username, username) !== 0) {
    ui.alert('Tên đăng nhập đã tồn tại.');
    return;
  }

  const password = newPassword_();
  appendAccount_(sheet, headers, username, password,
    new Date(Date.now() + days * 86400000), true);
  ui.alert('Đã tạo tài khoản',
    'Tên đăng nhập: ' + username + '\nMật khẩu: ' + password +
    '\n\nMật khẩu chỉ hiển thị một lần, hãy gửi cho người dùng ngay.', ui.ButtonSet.OK);
}

function resetPassword() {
  const ctx = selectedRow_();
  const password = newPassword_();
  ctx.sheet.getRange(ctx.row, ctx.headers.PasswordHash).setValue(makePasswordHash_(password));
  SpreadsheetApp.getUi().alert('Mật khẩu mới', password + '\n\nChỉ hiển thị một lần.',
    SpreadsheetApp.getUi().ButtonSet.OK);
}

function activateAccount() {
  const ctx = selectedRow_();
  const ui = SpreadsheetApp.getUi();
  const account = readAccount_(ctx.sheet, ctx.headers, ctx.row);
  if (!account.expiresUtc) {
    const days = Number(ask_(ui, 'Số ngày sử dụng kể từ hôm nay (1-3650):'));
    if (!Number.isInteger(days) || days < 1 || days > 3650) {
      ui.alert('Số ngày phải là số nguyên từ 1 đến 3650.');
      return;
    }
    ctx.sheet.getRange(ctx.row, ctx.headers.ExpiresUtc)
      .setValue(new Date(Date.now() + days * 86400000));
  }
  ctx.sheet.getRange(ctx.row, ctx.headers.IsActive).setValue(true);
  ui.alert('Đã kích hoạt tài khoản ' + account.username + '.');
}

function deactivateAccount() {
  const ctx = selectedRow_();
  ctx.sheet.getRange(ctx.row, ctx.headers.IsActive).setValue(false);
  SpreadsheetApp.getUi().alert('Đã vô hiệu hóa tài khoản.');
}

function extendAccount() {
  const ctx = selectedRow_();
  const ui = SpreadsheetApp.getUi();
  const days = Number(ask_(ui, 'Gia hạn thêm bao nhiêu ngày (1-3650):'));
  if (!Number.isInteger(days) || days < 1 || days > 3650) {
    ui.alert('Số ngày phải là số nguyên từ 1 đến 3650.');
    return;
  }
  const account = readAccount_(ctx.sheet, ctx.headers, ctx.row);
  const base = account.expiresUtc && account.expiresUtc.getTime() > Date.now()
    ? account.expiresUtc.getTime() : Date.now();
  ctx.sheet.getRange(ctx.row, ctx.headers.ExpiresUtc).setValue(new Date(base + days * 86400000));
  ui.alert('Đã gia hạn thêm ' + days + ' ngày.');
}

function ask_(ui, text) {
  const response = ui.prompt('ManageLogin Auth', text, ui.ButtonSet.OK_CANCEL);
  return response.getSelectedButton() === ui.Button.OK ? response.getResponseText().trim() : '';
}

function selectedRow_() {
  const sheet = SpreadsheetApp.getActiveSpreadsheet().getActiveSheet();
  if (sheet.getName() !== ACCOUNT_SHEET) {
    throw new Error('Hãy chọn một dòng trong sheet ' + ACCOUNT_SHEET + '.');
  }
  const row = sheet.getActiveRange().getRow();
  if (row < 2) {
    throw new Error('Hãy chọn một dòng dữ liệu, không chọn hàng tiêu đề.');
  }
  return { sheet: sheet, row: row, headers: headerMap_(sheet) };
}

// ---------------------------------------------------------------- Sheet helpers

function prop_(name) {
  return PropertiesService.getScriptProperties().getProperty(name);
}

function spreadsheet_() {
  const id = prop_('AUTH_SHEET_ID');
  if (!id) {
    throw new Error('Missing Script Property: AUTH_SHEET_ID');
  }
  return SpreadsheetApp.openById(id);
}

function accountSheet_() {
  const sheet = spreadsheet_().getSheetByName(ACCOUNT_SHEET);
  if (!sheet) {
    throw new Error('Chưa có sheet ' + ACCOUNT_SHEET + '. Hãy chạy setupSheets().');
  }
  return sheet;
}

function ensureStorage_() {
  const book = spreadsheet_();
  let sheet = book.getSheetByName(ACCOUNT_SHEET);
  if (!sheet) {
    sheet = book.insertSheet(ACCOUNT_SHEET);
  }
  if (sheet.getLastRow() === 0) {
    sheet.getRange(1, 1, 1, HEADERS.length).setValues([HEADERS]);
    sheet.setFrozenRows(1);
  }
  const map = headerMap_(sheet);
  // Định dạng chỉ áp một lần cho mỗi phiên bản (setupSheets ép áp lại), tránh làm chậm mỗi request.
  if (prop_('STORAGE_VERSION') !== STORAGE_VERSION) {
    formatSheet_(book, sheet, map);
    PropertiesService.getScriptProperties().setProperty('STORAGE_VERSION', STORAGE_VERSION);
  }
}

// ExpiresUtc: ô ngày giờ (để trống = không hết hạn). IsActive: hộp kiểm tích/bỏ tích để bật/tắt tài khoản.
function formatSheet_(book, sheet, map) {
  book.setSpreadsheetTimeZone(TIME_ZONE);
  const rows = Math.max(sheet.getMaxRows() - 1, 1);
  sheet.getRange(2, map.CreatedUtc, rows, 1).setNumberFormat(DATE_FORMAT);
  sheet.getRange(2, map.ExpiresUtc, rows, 1)
    .setNumberFormat(DATE_FORMAT)
    .setDataValidation(SpreadsheetApp.newDataValidation()
      .requireDate()
      .setAllowInvalid(false)
      .setHelpText('Ngày giờ hết hạn (UTC). Để trống = không hết hạn.')
      .build());
  sheet.getRange(2, map.IsActive, rows, 1)
    .setDataValidation(SpreadsheetApp.newDataValidation().requireCheckbox().build())
    .setHorizontalAlignment('center');
}

function headerMap_(sheet) {
  const row = sheet.getRange(1, 1, 1, sheet.getLastColumn()).getDisplayValues()[0];
  const result = {};
  row.forEach(function (header, index) {
    if (header) {
      result[String(header).trim()] = index + 1;
    }
  });
  HEADERS.forEach(function (header) {
    if (!result[header]) {
      throw new Error('Sheet ' + sheet.getName() + ' thiếu cột ' + header + '.');
    }
  });
  return result;
}

function appendAccount_(sheet, headers, username, password, expiresUtc, isActive) {
  const values = new Array(sheet.getLastColumn()).fill('');
  values[headers.Username - 1] = username;
  values[headers.PasswordHash - 1] = makePasswordHash_(password);
  values[headers.CreatedUtc - 1] = new Date();
  values[headers.ExpiresUtc - 1] = expiresUtc || '';
  values[headers.IsActive - 1] = isActive;
  // Không dùng appendRow: ô hộp kiểm có thể khiến "dòng cuối có dữ liệu" bị đẩy xuống cuối sheet.
  const row = lastDataRow_(sheet, headers) + 1;
  sheet.getRange(row, 1, 1, values.length).setValues([values]);
}

// Dòng cuối cùng có Username (1 nếu chưa có tài khoản nào).
function lastDataRow_(sheet, headers) {
  const lastRow = sheet.getLastRow();
  if (lastRow < 2) {
    return 1;
  }
  const values = sheet.getRange(2, headers.Username, lastRow - 1, 1).getDisplayValues();
  for (let i = values.length - 1; i >= 0; i -= 1) {
    if (String(values[i][0]).trim() !== '') {
      return i + 2;
    }
  }
  return 1;
}

function findRow_(sheet, column, expected) {
  const lastRow = sheet.getLastRow();
  if (lastRow < 2) {
    return 0;
  }
  const values = sheet.getRange(2, column, lastRow - 1, 1).getDisplayValues();
  const target = String(expected || '').trim().toUpperCase();
  for (let i = 0; i < values.length; i += 1) {
    if (String(values[i][0]).trim().toUpperCase() === target) {
      return i + 2;
    }
  }
  return 0;
}

function countInactive_(sheet, headers) {
  const lastRow = sheet.getLastRow();
  if (lastRow < 2) {
    return 0;
  }
  const width = Math.max(headers.Username, headers.IsActive);
  return sheet.getRange(2, 1, lastRow - 1, width).getValues()
    .filter(function (row) {
      return String(row[headers.Username - 1]).trim() !== '' &&
        !parseBool_(row[headers.IsActive - 1]);
    }).length;
}

function readAccount_(sheet, headers, row) {
  const values = sheet.getRange(row, 1, 1, sheet.getLastColumn()).getValues()[0];
  const at = function (name) { return values[headers[name] - 1]; };
  return {
    username: String(at('Username') || '').trim(),
    passwordHash: String(at('PasswordHash') || '').trim(),
    expiresUtc: parseDate_(at('ExpiresUtc')),
    isActive: parseBool_(at('IsActive'))
  };
}

function parseBool_(value) {
  return value === true || String(value || '').trim().toUpperCase() === 'TRUE';
}

function parseDate_(value) {
  if (value === '' || value === null || value === undefined) {
    return null;
  }
  const parsed = value instanceof Date ? value : new Date(String(value));
  return Number.isNaN(parsed.getTime()) ? null : parsed;
}

function normalizeHash_(value) {
  return String(value || '').replace(/-/g, '').replace(/\s/g, '').trim().toUpperCase();
}

function json_(success, code, message, lease, clientCredential) {
  const body = { success: success, code: code, message: message };
  if (lease) { body.lease = lease; }
  if (clientCredential) { body.clientCredential = clientCredential; }
  return ContentService.createTextOutput(JSON.stringify(body))
    .setMimeType(ContentService.MimeType.JSON);
}

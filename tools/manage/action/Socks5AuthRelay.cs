using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ManageLogin.tools.manage.action
{
    /// <summary>
    /// Chrome không hỗ trợ nhúng username/password vào "--proxy-server" cho proxy SOCKS5 (giới hạn có
    /// thật của Chrome, không phải lỗi của ManageLogin) - nên nếu proxy SOCKS5 yêu cầu xác thực, Chrome
    /// không thể tự đăng nhập được, dù ManageLogin đã lưu đúng username/password.
    ///
    /// Class này chạy một proxy SOCKS5 "trung chuyển" (relay) ngay trên máy, lắng nghe ở 127.0.0.1 với
    /// một cổng ngẫu nhiên còn trống: Chrome kết nối vào relay này KHÔNG cần đăng nhập, còn relay thì tự
    /// kết nối và xác thực (username/password) với proxy SOCKS5 thật ở phía sau, rồi chuyển tiếp dữ liệu
    /// hai chiều nguyên vẹn. Đây chính là kỹ thuật mà các trình duyệt antidetect (OmniLogin...) vẫn dùng
    /// để "qua mặt" giới hạn này của Chrome - đã được xác nhận qua thực tế: cùng một proxy, OmniLogin
    /// kết nối được vì nó tự xác thực thay Chrome theo đúng cách này.
    /// </summary>
    public sealed class Socks5AuthRelay : IDisposable
    {
        private readonly string _upstreamHost;
        private readonly int _upstreamPort;
        private readonly string _username;
        private readonly string _password;
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new();

        /// <summary>Cổng cục bộ (127.0.0.1) mà Chrome sẽ trỏ "--proxy-server" vào.</summary>
        public int LocalPort { get; }

        private Socks5AuthRelay(TcpListener listener, string upstreamHost, int upstreamPort, string username, string password)
        {
            _listener = listener;
            _upstreamHost = upstreamHost;
            _upstreamPort = upstreamPort;
            _username = username;
            _password = password;
            LocalPort = ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        /// <summary>Khởi động relay trên một cổng rảnh ở 127.0.0.1 và bắt đầu chấp nhận kết nối ngay.</summary>
        public static Socks5AuthRelay Start(string upstreamHost, int upstreamPort, string username, string password)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var relay = new Socks5AuthRelay(listener, upstreamHost, upstreamPort, username, password);
            relay.AcceptLoop();
            return relay;
        }

        private async void AcceptLoop()
        {
            try
            {
                while (!_cts.IsCancellationRequested)
                {
                    TcpClient client;
                    try
                    {
                        client = await _listener.AcceptTcpClientAsync(_cts.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (ObjectDisposedException)
                    {
                        break;
                    }

                    _ = HandleClientAsync(client, _cts.Token);
                }
            }
            catch
            {
                // Relay đang được Dispose (Chrome đã đóng) - dừng vòng lặp, không cần báo lỗi.
            }
        }

        /// <summary>Xử lý một kết nối từ Chrome: bắt tay SOCKS5 (không auth) rồi bắc cầu sang proxy thật (có auth).</summary>
        private async Task HandleClientAsync(TcpClient localClient, CancellationToken ct)
        {
            using var _ = localClient;
            try
            {
                using var localStream = localClient.GetStream();

                // ── Bước 1: bắt tay với Chrome - luôn chấp nhận "không cần đăng nhập" (0x00) ──
                var greeting = await ReadExactAsync(localStream, 2, ct); // VER, NMETHODS
                if (greeting[0] != 0x05) return;
                int nMethods = greeting[1];
                if (nMethods > 0)
                    await ReadExactAsync(localStream, nMethods, ct); // bỏ qua danh sách METHODS Chrome gửi
                await localStream.WriteAsync(new byte[] { 0x05, 0x00 }, ct);

                // ── Bước 2: đọc yêu cầu CONNECT của Chrome (chỉ hỗ trợ CONNECT, đủ cho việc duyệt web) ──
                var reqHeader = await ReadExactAsync(localStream, 4, ct); // VER, CMD, RSV, ATYP
                if (reqHeader[0] != 0x05 || reqHeader[1] != 0x01)
                {
                    await WriteSocksReply(localStream, 0x07, ct); // Command not supported
                    return;
                }

                byte atyp = reqHeader[3];
                byte[] addrBytes;
                if (atyp == 0x01) // IPv4
                {
                    addrBytes = await ReadExactAsync(localStream, 4, ct);
                }
                else if (atyp == 0x04) // IPv6
                {
                    addrBytes = await ReadExactAsync(localStream, 16, ct);
                }
                else if (atyp == 0x03) // Domain name
                {
                    var lenBuf = await ReadExactAsync(localStream, 1, ct);
                    var domain = await ReadExactAsync(localStream, lenBuf[0], ct);
                    addrBytes = new byte[1 + domain.Length];
                    addrBytes[0] = lenBuf[0];
                    Array.Copy(domain, 0, addrBytes, 1, domain.Length);
                }
                else
                {
                    await WriteSocksReply(localStream, 0x08, ct); // Address type not supported
                    return;
                }
                var portBytes = await ReadExactAsync(localStream, 2, ct);

                // ── Bước 3: kết nối và xác thực với proxy SOCKS5 thật ở phía sau ──
                using var upstreamClient = new TcpClient();
                try
                {
                    await upstreamClient.ConnectAsync(_upstreamHost, _upstreamPort, ct);
                }
                catch
                {
                    await WriteSocksReply(localStream, 0x01, ct); // General failure - không kết nối được proxy thật
                    return;
                }
                using var upstreamStream = upstreamClient.GetStream();

                // Chào hỏi proxy thật: đề nghị cả "không cần đăng nhập" và "username/password"
                await upstreamStream.WriteAsync(new byte[] { 0x05, 0x02, 0x00, 0x02 }, ct);
                var upstreamGreetingReply = await ReadExactAsync(upstreamStream, 2, ct);
                if (upstreamGreetingReply[0] != 0x05)
                {
                    await WriteSocksReply(localStream, 0x01, ct);
                    return;
                }

                if (upstreamGreetingReply[1] == 0x02)
                {
                    // Xác thực username/password theo RFC 1929
                    var uBytes = Encoding.UTF8.GetBytes(_username ?? string.Empty);
                    var pBytes = Encoding.UTF8.GetBytes(_password ?? string.Empty);
                    var authReq = new byte[3 + uBytes.Length + pBytes.Length];
                    authReq[0] = 0x01;
                    authReq[1] = (byte)uBytes.Length;
                    Array.Copy(uBytes, 0, authReq, 2, uBytes.Length);
                    authReq[2 + uBytes.Length] = (byte)pBytes.Length;
                    Array.Copy(pBytes, 0, authReq, 3 + uBytes.Length, pBytes.Length);
                    await upstreamStream.WriteAsync(authReq, ct);

                    var authReply = await ReadExactAsync(upstreamStream, 2, ct);
                    if (authReply[1] != 0x00)
                    {
                        await WriteSocksReply(localStream, 0x01, ct); // proxy thật từ chối username/password
                        return;
                    }
                }
                else if (upstreamGreetingReply[1] != 0x00)
                {
                    // Proxy thật không chấp nhận cả "không đăng nhập" lẫn "username/password"
                    await WriteSocksReply(localStream, 0x01, ct);
                    return;
                }

                // Gửi yêu cầu CONNECT tới đúng địa chỉ đích mà Chrome đã yêu cầu ban đầu
                var connectReq = new byte[4 + addrBytes.Length + 2];
                connectReq[0] = 0x05;
                connectReq[1] = 0x01; // CONNECT
                connectReq[2] = 0x00;
                connectReq[3] = atyp;
                Array.Copy(addrBytes, 0, connectReq, 4, addrBytes.Length);
                Array.Copy(portBytes, 0, connectReq, 4 + addrBytes.Length, 2);
                await upstreamStream.WriteAsync(connectReq, ct);

                var connectReplyHeader = await ReadExactAsync(upstreamStream, 4, ct); // VER REP RSV ATYP
                if (connectReplyHeader[0] != 0x05)
                {
                    await WriteSocksReply(localStream, 0x01, ct);
                    return;
                }

                byte replyAtyp = connectReplyHeader[3];
                int addrLen;
                if (replyAtyp == 0x01) addrLen = 4;
                else if (replyAtyp == 0x04) addrLen = 16;
                else if (replyAtyp == 0x03)
                {
                    var lenBuf = await ReadExactAsync(upstreamStream, 1, ct);
                    addrLen = lenBuf[0];
                }
                else
                {
                    addrLen = 0;
                }
                if (addrLen > 0)
                    await ReadExactAsync(upstreamStream, addrLen, ct);
                await ReadExactAsync(upstreamStream, 2, ct); // BND.PORT - bỏ qua, không cần dùng tới

                if (connectReplyHeader[1] != 0x00)
                {
                    // Trả đúng mã lỗi SOCKS5 mà proxy thật báo về cho Chrome biết
                    await WriteSocksReply(localStream, connectReplyHeader[1], ct);
                    return;
                }

                // Thành công - báo cho Chrome là đã kết nối xong, sẵn sàng truyền dữ liệu
                await WriteSocksReply(localStream, 0x00, ct);

                // ── Bước 4: bơm dữ liệu hai chiều cho tới khi một trong hai bên đóng kết nối ──
                var toUpstream = PumpAsync(localStream, upstreamStream, ct);
                var toLocal = PumpAsync(upstreamStream, localStream, ct);
                await Task.WhenAny(toUpstream, toLocal);
            }
            catch
            {
                // Một kết nối bị lỗi/đóng giữa chừng - đây chỉ là 1 trong nhiều kết nối Chrome mở qua relay,
                // không ảnh hưởng tới các kết nối khác, nên bỏ qua thay vì làm crash cả relay.
            }
        }

        private static async Task WriteSocksReply(NetworkStream stream, byte replyCode, CancellationToken ct)
        {
            // VER=5, REP=replyCode, RSV=0, ATYP=1 (IPv4), BND.ADDR=0.0.0.0, BND.PORT=0
            var reply = new byte[] { 0x05, replyCode, 0x00, 0x01, 0, 0, 0, 0, 0, 0 };
            try { await stream.WriteAsync(reply, ct); } catch { /* kết nối có thể đã đóng */ }
        }

        private static async Task<byte[]> ReadExactAsync(NetworkStream stream, int count, CancellationToken ct)
        {
            var buffer = new byte[count];
            int offset = 0;
            while (offset < count)
            {
                int read = await stream.ReadAsync(buffer.AsMemory(offset, count - offset), ct);
                if (read == 0)
                    throw new IOException("Kết nối đã đóng khi đang đọc dữ liệu SOCKS5.");
                offset += read;
            }
            return buffer;
        }

        private static async Task PumpAsync(NetworkStream from, NetworkStream to, CancellationToken ct)
        {
            var buffer = new byte[16 * 1024];
            try
            {
                int read;
                while ((read = await from.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
                {
                    await to.WriteAsync(buffer.AsMemory(0, read), ct);
                }
            }
            catch
            {
                // Một bên đóng kết nối (Chrome đóng tab, hoặc đích đã trả lời xong) - kết thúc bình thường.
            }
        }

        public void Dispose()
        {
            try { _cts.Cancel(); } catch { /* đã hủy rồi */ }
            try { _listener.Stop(); } catch { /* đã dừng rồi */ }
            _cts.Dispose();
        }
    }
}

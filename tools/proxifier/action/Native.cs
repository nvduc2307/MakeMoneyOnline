using System.ComponentModel;
using System.Runtime.InteropServices;
using System.IO;

namespace ManageLogin.tools.proxifier.action;

// WinDivert 2.x C API. WinDivert.dll và WinDivert64.sys phải nằm cạnh PersonalProxifier.exe.
internal static class Native
{
    public const int LayerNetwork = 0;

    [DllImport("WinDivert.dll", SetLastError = true, CharSet = CharSet.Ansi)]
    public static extern IntPtr WinDivertOpen(string filter, int layer, short priority, ulong flags);

    [DllImport("WinDivert.dll", SetLastError = true)]
    public static extern bool WinDivertRecv(IntPtr handle, byte[] packet, uint packetLen, out uint recvLen, byte[] addr);

    [DllImport("WinDivert.dll", SetLastError = true)]
    public static extern bool WinDivertSend(IntPtr handle, byte[] packet, uint packetLen, out uint sendLen, byte[] addr);

    [DllImport("WinDivert.dll", SetLastError = true)]
    public static extern bool WinDivertClose(IntPtr handle);

    [DllImport("WinDivert.dll")]
    public static extern uint WinDivertHelperCalcChecksums(byte[] packet, uint packetLen, byte[] addr, ulong flags);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool order, int af, int tableClass, uint reserved);

    // Bảng cổng TCP IPv4 cục bộ -> PID chủ sở hữu.
    public static Dictionary<int, int> TcpPortOwners()
    {
        const int AF_INET = 2, TCP_TABLE_OWNER_PID_ALL = 5, ERROR_INSUFFICIENT_BUFFER = 122;
        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, true, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0);

        for (int attempt = 0; attempt < 5; attempt++)
        {
            var buf = Marshal.AllocHGlobal(size);
            try
            {
                uint rc = GetExtendedTcpTable(buf, ref size, true, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0);
                if (rc == ERROR_INSUFFICIENT_BUFFER) continue;
                if (rc != 0) throw new Win32Exception((int)rc, "GetExtendedTcpTable");

                var bytes = new byte[size];
                Marshal.Copy(buf, bytes, 0, size);
                int n = BitConverter.ToInt32(bytes, 0);
                var map = new Dictionary<int, int>();
                for (int i = 0; i < n; i++)
                {
                    // MIB_TCPROW_OWNER_PID: 24 byte; localPort ở offset 8 (network order), owningPid ở offset 20
                    int off = 4 + i * 24;
                    int port = (bytes[off + 8] << 8) | bytes[off + 9];
                    map[port] = BitConverter.ToInt32(bytes, off + 20);
                }
                return map;
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        throw new InvalidOperationException("GetExtendedTcpTable: không đủ bộ nhớ đệm");
    }
}

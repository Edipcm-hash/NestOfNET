using System;
using System.Collections.Generic;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;

namespace Cable.Net
{
    internal sealed class FlowOwner
    {
        public int Pid;
        public string ImageName = "";
        public string ImagePath = "";
        public override string ToString() { return ImageName + " (" + Pid + ")"; }
    }

    /// <summary>
    /// Maps a captured 4-tuple back to the process that owns it. The owner table is cached
    /// for a short interval: a browser opening ten sockets should not pay for ten full
    /// GetExtendedTcpTable scans. A missing entry forces one refresh so a new connection is
    /// not misrouted. Image paths have their own 30 s cache.
    /// </summary>
    internal static class ProcessLookup
    {
        private const int AfInet = 2;
        private const int TcpTableOwnerPidAll = 5;
        private const int UdpTableOwnerPid = 1;
        private const uint ErrorInsufficientBuffer = 122;

        [DllImport("iphlpapi.dll", SetLastError = true)]
        private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool order, int addressFamily, int tableClass, uint reserved);
        [DllImport("iphlpapi.dll", SetLastError = true)]
        private static extern uint GetExtendedUdpTable(IntPtr table, ref int size, bool order, int addressFamily, int tableClass, uint reserved);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, StringBuilder name, ref int size);

        private const uint ProcessQueryLimitedInformation = 0x1000;
        private static readonly TimeSpan TableTtl = TimeSpan.FromMilliseconds(250);
        private static readonly object Gate = new object();

        private struct TcpRow
        {
            public uint RemoteAddress;
            public int RemotePortNetwork;
            public int LocalPortNetwork;
            public int Pid;
        }

        private struct UdpRow
        {
            public int LocalPortNetwork;
            public int Pid;
        }

        private static List<TcpRow> _tcpRows;
        private static DateTime _tcpAt = DateTime.MinValue;
        private static List<UdpRow> _udpRows;
        private static DateTime _udpAt = DateTime.MinValue;

        private sealed class CacheEntry
        {
            public FlowOwner Owner;
            public DateTime At;
        }

        private static readonly Dictionary<int, CacheEntry> ImageCache = new Dictionary<int, CacheEntry>();

        public static FlowOwner ForTcp(IPAddress remote, int remotePort, int localPort)
        {
            uint remoteValue = RemoteValue(remote);
            int remotePortNetwork = NetworkPort(remotePort);
            int localPortNetwork = NetworkPort(localPort);
            int pid = 0;
            lock (Gate)
            {
                if (_tcpRows == null || DateTime.UtcNow - _tcpAt > TableTtl) RefreshTcpLocked();
                pid = FindTcpLocked(remoteValue, remotePortNetwork, localPortNetwork);
                if (pid == 0)
                {
                    RefreshTcpLocked();
                    pid = FindTcpLocked(remoteValue, remotePortNetwork, localPortNetwork);
                }
            }
            if (pid == 0) return null;
            var owner = new FlowOwner();
            owner.Pid = pid;
            FillImage(owner);
            return owner;
        }

        public static FlowOwner ForUdp(int localPort)
        {
            int localPortNetwork = NetworkPort(localPort);
            int pid = 0;
            lock (Gate)
            {
                if (_udpRows == null || DateTime.UtcNow - _udpAt > TableTtl) RefreshUdpLocked();
                pid = FindUdpLocked(localPortNetwork);
                if (pid == 0)
                {
                    RefreshUdpLocked();
                    pid = FindUdpLocked(localPortNetwork);
                }
            }
            if (pid == 0) return null;
            var owner = new FlowOwner();
            owner.Pid = pid;
            FillImage(owner);
            return owner;
        }

        private static int FindTcpLocked(uint remoteAddress, int remotePort, int localPort)
        {
            if (_tcpRows == null) return 0;
            foreach (TcpRow row in _tcpRows)
            {
                if (row.LocalPortNetwork == localPort && row.RemotePortNetwork == remotePort &&
                    row.RemoteAddress == remoteAddress) return row.Pid;
            }
            return 0;
        }

        private static int FindUdpLocked(int localPort)
        {
            if (_udpRows == null) return 0;
            foreach (UdpRow row in _udpRows)
            {
                if (row.LocalPortNetwork == localPort) return row.Pid;
            }
            return 0;
        }

        private static void RefreshTcpLocked()
        {
            IntPtr table = IntPtr.Zero;
            try
            {
                int size = 0;
                uint status = GetExtendedTcpTable(IntPtr.Zero, ref size, false, AfInet, TcpTableOwnerPidAll, 0);
                if (status != ErrorInsufficientBuffer && status != 0) return;
                if (size <= 0) return;
                table = Marshal.AllocHGlobal(size);
                status = GetExtendedTcpTable(table, ref size, false, AfInet, TcpTableOwnerPidAll, 0);
                if (status != 0) return;

                int count = Marshal.ReadInt32(table);
                IntPtr row = new IntPtr(table.ToInt64() + 4);
                var rows = new List<TcpRow>(count);
                for (int i = 0; i < count; i++)
                {
                    // MIB_TCPROW_OWNER_PID: state(0) localAddr(4) localPort(8) remoteAddr(12)
                    //                       remotePort(16) owningPid(20)
                    IntPtr current = new IntPtr(row.ToInt64() + i * 24);
                    var entry = new TcpRow();
                    entry.LocalPortNetwork = Marshal.ReadInt32(current, 8);
                    entry.RemoteAddress = (uint)Marshal.ReadInt32(current, 12);
                    entry.RemotePortNetwork = Marshal.ReadInt32(current, 16);
                    entry.Pid = Marshal.ReadInt32(current, 20);
                    rows.Add(entry);
                }
                _tcpRows = rows;
                _tcpAt = DateTime.UtcNow;
            }
            catch { }
            finally
            {
                if (table != IntPtr.Zero) Marshal.FreeHGlobal(table);
            }
        }

        private static void RefreshUdpLocked()
        {
            IntPtr table = IntPtr.Zero;
            try
            {
                int size = 0;
                uint status = GetExtendedUdpTable(IntPtr.Zero, ref size, false, AfInet, UdpTableOwnerPid, 0);
                if (status != ErrorInsufficientBuffer && status != 0) return;
                if (size <= 0) return;
                table = Marshal.AllocHGlobal(size);
                status = GetExtendedUdpTable(table, ref size, false, AfInet, UdpTableOwnerPid, 0);
                if (status != 0) return;

                int count = Marshal.ReadInt32(table);
                IntPtr row = new IntPtr(table.ToInt64() + 4);
                var rows = new List<UdpRow>(count);
                for (int i = 0; i < count; i++)
                {
                    IntPtr current = new IntPtr(row.ToInt64() + i * 12);
                    var entry = new UdpRow();
                    entry.LocalPortNetwork = Marshal.ReadInt32(current, 4);
                    entry.Pid = Marshal.ReadInt32(current, 8);
                    rows.Add(entry);
                }
                _udpRows = rows;
                _udpAt = DateTime.UtcNow;
            }
            catch { }
            finally
            {
                if (table != IntPtr.Zero) Marshal.FreeHGlobal(table);
            }
        }

        private static uint RemoteValue(IPAddress remote)
        {
            byte[] bytes = remote.GetAddressBytes();
            return (uint)(bytes[0] | (bytes[1] << 8) | (bytes[2] << 16) | (bytes[3] << 24));
        }

        private static int NetworkPort(int port)
        {
            return ((port & 0xFF) << 8) | ((port >> 8) & 0xFF);
        }

        private static void FillImage(FlowOwner owner)
        {
            lock (Gate)
            {
                CacheEntry cached;
                if (ImageCache.TryGetValue(owner.Pid, out cached) && (DateTime.UtcNow - cached.At).TotalSeconds < 30)
                {
                    owner.ImageName = cached.Owner.ImageName;
                    owner.ImagePath = cached.Owner.ImagePath;
                    return;
                }
            }
            string path = ImagePath(owner.Pid);
            owner.ImagePath = path;
            owner.ImageName = string.IsNullOrEmpty(path) ? "" : System.IO.Path.GetFileName(path);
            lock (Gate)
            {
                var entry = new CacheEntry();
                entry.Owner = owner;
                entry.At = DateTime.UtcNow;
                ImageCache[owner.Pid] = entry;
            }
        }

        private static string ImagePath(int pid)
        {
            IntPtr handle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
            if (handle == IntPtr.Zero) return "";
            try
            {
                var builder = new StringBuilder(1024);
                int size = builder.Capacity;
                if (QueryFullProcessImageNameW(handle, 0, builder, ref size)) return builder.ToString();
                return "";
            }
            finally { CloseHandle(handle); }
        }
    }
}

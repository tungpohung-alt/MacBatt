using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MacBatt
{
    public sealed class SmcKeyInfo
    {
        public byte Length;
        public string Type;
        public byte Flags;
    }

    internal interface ISmcTransport : IDisposable
    {
        string Name { get; }
        SmcKeyInfo GetKeyInfo(string key);
        byte[] ReadKey(string key, int length);
        bool WriteKey(string key, byte[] data);
    }

    /// <summary>
    /// Shared InpOut32/x64 P/Invoke wrapper and ACPI\APP0001 resource discovery.
    /// Supports BOTH Legacy Port SMC (2012-2017 Intel Macs) and MMIO SMC (2018-2020 T2 Macs).
    /// Protocol derived from MIT-licensed john7rho/fancamp &amp; Ryfferty/BootCampCharge.
    /// </summary>
    public sealed class SmcClient : IDisposable
    {
        internal const string DllName = "inpoutx64.dll";
        private const string SmcAcpiId = "ACPI\\APP0001";

        internal const byte CmdRead    = 0x10;
        internal const byte CmdWrite   = 0x11;
        internal const byte CmdKeyInfo = 0x13;

        private readonly ISmcTransport _transport;
        private readonly Dictionary<string, SmcKeyInfo> _infoCache = new Dictionary<string, SmcKeyInfo>();
        private readonly object _cacheLock = new object();

        public string TransportName { get { return _transport.Name; } }

        // ---- InpOut P/Invoke ----
        [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
        private static extern bool IsInpOutDriverOpen();

        [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
        internal static extern byte DlPortReadPortUchar(ushort port);

        [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
        internal static extern void DlPortWritePortUchar(ushort port, byte value);

        [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
        internal static extern IntPtr MapPhysToLin(IntPtr physAddr, uint size, out IntPtr physMemHandle);

        [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
        internal static extern bool UnmapPhysicalMemory(IntPtr physMemHandle, IntPtr linAddr);

        // ---- cfgmgr32.dll ----
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern uint CM_Get_Device_ID_List_SizeW(out uint len, string filter, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern uint CM_Get_Device_ID_ListW(string filter, char[] buffer, uint bufferLen, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern uint CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);

        [DllImport("cfgmgr32.dll")]
        private static extern uint CM_Get_First_Log_Conf(out IntPtr logConf, uint devInst, uint flags);

        [DllImport("cfgmgr32.dll")]
        private static extern uint CM_Get_Next_Res_Des(out IntPtr resDes, IntPtr prev, uint forResource, out uint resourceId, uint flags);

        [DllImport("cfgmgr32.dll")]
        private static extern uint CM_Get_Res_Des_Data_Size(out uint size, IntPtr resDes, uint flags);

        [DllImport("cfgmgr32.dll")]
        private static extern uint CM_Get_Res_Des_Data(IntPtr resDes, byte[] buffer, uint bufferLen, uint flags);

        [DllImport("cfgmgr32.dll")]
        private static extern uint CM_Free_Res_Des_Handle(IntPtr resDes);

        [DllImport("cfgmgr32.dll")]
        private static extern uint CM_Free_Log_Conf_Handle(IntPtr logConf);

        private sealed class ResRange
        {
            public ulong Start;
            public uint Length;
        }

        private SmcClient(ISmcTransport transport)
        {
            _transport = transport;
        }

        public static bool DllExists()
        {
            return File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, DllName));
        }

        public static bool IsDriverReady()
        {
            if (!DllExists()) return false;
            try { return IsInpOutDriverOpen(); }
            catch { return false; }
        }

        public static SmcClient Open()
        {
            if (!DllExists())
                throw new FileNotFoundException(L10n.T(
                    "找不到 " + DllName + "，請確認與 MacBatt.exe 在同一資料夾。",
                    DllName + " not found. Please keep it in the same folder as MacBatt.exe."));
            if (!IsDriverReady())
                throw new InvalidOperationException(L10n.T(
                    "InpOut 驅動尚未開啟，請以系統管理員身分執行一次以完成載入。",
                    "InpOut driver is not open. Please run once as Administrator to load it."));

            List<ResRange> memRanges = new List<ResRange>();
            List<ResRange> ioRanges = new List<ResRange>();
            DiscoverResources(memRanges, ioRanges);

            // 1. Prefer T2 MMIO transport (2018-2020 Intel MacBooks)
            for (int i = 0; i < memRanges.Count; i++)
            {
                MmioTransport mmio = MmioTransport.TryOpen(memRanges[i].Start, memRanges[i].Length);
                if (mmio != null)
                {
                    return new SmcClient(mmio);
                }
            }

            // 2. Legacy I/O Port transport (2012-2017 Intel MacBooks)
            List<ushort> ports = new List<ushort>();
            for (int i = 0; i < ioRanges.Count; i++)
            {
                if (ioRanges[i].Start > 0 && ioRanges[i].Start <= 0xFFFF)
                {
                    ushort p = (ushort)ioRanges[i].Start;
                    if (!ports.Contains(p)) ports.Add(p);
                }
            }
            if (!ports.Contains(0x300)) ports.Add(0x300);

            for (int i = 0; i < ports.Count; i++)
            {
                PortTransport pt = new PortTransport(ports[i]);
                SmcKeyInfo test = pt.GetKeyInfo("#KEY");
                if (test != null && test.Length == 4)
                {
                    return new SmcClient(pt);
                }
                pt.Dispose();
            }

            throw new InvalidOperationException(L10n.T(
                "找不到可用的 Apple SMC 介面（僅支援 Intel 架構 MacBook 的 Boot Camp Windows）。",
                "No compatible Apple SMC interface found (only Intel MacBooks running Boot Camp Windows are supported)."));
        }

        private static void DiscoverResources(List<ResRange> memRanges, List<ResRange> ioRanges)
        {
            try
            {
                uint flags = 0x1 | 0x100; // FILTER_ENUMERATOR | FILTER_PRESENT
                uint len;
                if (CM_Get_Device_ID_List_SizeW(out len, SmcAcpiId, flags) != 0 || len == 0) return;
                char[] buf = new char[len];
                if (CM_Get_Device_ID_ListW(SmcAcpiId, buf, len, flags) != 0) return;

                string[] ids = new string(buf).Split(new char[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
                uint[] confTypes = new uint[] { 2, 3, 1, 0 }; // ALLOC, BOOT, FILTERED, BASIC

                for (int i = 0; i < ids.Length; i++)
                {
                    uint devInst;
                    if (CM_Locate_DevNodeW(out devInst, ids[i], 0) != 0) continue;

                    for (int c = 0; c < confTypes.Length; c++)
                    {
                        IntPtr logConf;
                        if (CM_Get_First_Log_Conf(out logConf, devInst, confTypes[c]) != 0) continue;
                        try
                        {
                            ReadResourceType(logConf, 1 /* Mem */, memRanges, false);
                            ReadResourceType(logConf, 7 /* MemLarge */, memRanges, true);
                            ReadResourceType(logConf, 2 /* IO */, ioRanges, false);
                        }
                        finally
                        {
                            CM_Free_Log_Conf_Handle(logConf);
                        }
                    }
                }
            }
            catch { }
        }

        private static void ReadResourceType(IntPtr logConf, uint resType, List<ResRange> dest, bool isLargeMem)
        {
            IntPtr cur = logConf;
            IntPtr next;
            uint resId;
            while (CM_Get_Next_Res_Des(out next, cur, resType, out resId, 0) == 0)
            {
                if (cur != logConf) CM_Free_Res_Des_Handle(cur);
                cur = next;
                uint size;
                if (CM_Get_Res_Des_Data_Size(out size, cur, 0) == 0 && size >= 24)
                {
                    byte[] data = new byte[size];
                    if (CM_Get_Res_Des_Data(cur, data, size, 0) == 0)
                    {
                        ulong start = BitConverter.ToUInt64(data, 8);
                        ulong end = BitConverter.ToUInt64(data, 16);
                        if (start > 0 && end >= start)
                        {
                            ulong rlen = end - start + 1;
                            if (rlen <= uint.MaxValue)
                            {
                                ResRange rr = new ResRange();
                                rr.Start = start;
                                rr.Length = (uint)rlen;
                                dest.Add(rr);
                            }
                        }
                    }
                }
            }
            if (cur != logConf) CM_Free_Res_Des_Handle(cur);
        }

        internal static void MicroDelay(int microseconds)
        {
            long ticks = (long)(microseconds * (Stopwatch.Frequency / 1000000.0));
            if (ticks < 1) ticks = 1;
            long start = Stopwatch.GetTimestamp();
            while (Stopwatch.GetTimestamp() - start < ticks) { }
        }

        public SmcKeyInfo GetKeyInfo(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length != 4) return null;
            lock (_cacheLock)
            {
                SmcKeyInfo cached;
                if (_infoCache.TryGetValue(key, out cached)) return cached;
            }
            SmcKeyInfo info = _transport.GetKeyInfo(key);
            lock (_cacheLock)
            {
                _infoCache[key] = info;
            }
            return info;
        }

        public bool KeyExists(string key)
        {
            return GetKeyInfo(key) != null;
        }

        public byte[] ReadRaw(string key)
        {
            SmcKeyInfo info = GetKeyInfo(key);
            if (info == null) return null;
            return _transport.ReadKey(key, info.Length);
        }

        public int? ReadUInt8(string key)
        {
            byte[] b = ReadRaw(key);
            if (b == null || b.Length < 1) return null;
            return b[0];
        }

        public int? ReadUInt16(string key)
        {
            byte[] b = ReadRaw(key);
            if (b == null || b.Length < 2) return null;
            return (b[0] << 8) | b[1];
        }

        public int? ReadInt16(string key)
        {
            byte[] b = ReadRaw(key);
            if (b == null || b.Length < 2) return null;
            int v = (b[0] << 8) | b[1];
            if (v >= 0x8000) v -= 0x10000;
            return v;
        }

        public double? ReadSp78(string key)
        {
            int? v = ReadInt16(key);
            if (!v.HasValue) return null;
            return v.Value / 256.0;
        }

        public double? ReadFirstSp78(string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                double? v = ReadSp78(keys[i]);
                if (v.HasValue && v.Value > -20.0 && v.Value < 120.0)
                {
                    return v;
                }
            }
            return null;
        }

        public bool WriteUInt8Verified(string key, byte value)
        {
            SmcKeyInfo info = GetKeyInfo(key);
            if (info == null || info.Length != 1) return false;
            if (!_transport.WriteKey(key, new byte[] { value })) return false;
            Thread.Sleep(150);
            int? rb = ReadUInt8(key);
            return rb.HasValue && rb.Value == value;
        }

        public void Dispose()
        {
            if (_transport != null) _transport.Dispose();
        }

        // =========================================================================
        // 1. Legacy I/O Port Transport (2012-2017 Intel MacBooks, port 0x300/0x304)
        // =========================================================================
        private sealed class PortTransport : ISmcTransport
        {
            private const byte StatusDataReady = 0x01;
            private const byte StatusSettling  = 0x02;
            private const byte StatusAccepted  = 0x04;
            private const int Retries = 3;

            private readonly ushort _dataPort;
            private readonly ushort _cmdPort;
            private readonly object _gate = new object();

            public string Name { get { return string.Format("Port 0x{0:X3}", _dataPort); } }

            public PortTransport(ushort portBase)
            {
                _dataPort = portBase;
                _cmdPort = (ushort)(portBase + 4);
            }

            private bool SendByte(byte value, ushort port)
            {
                DlPortWritePortUchar(port, value);
                for (int i = 0; i < 16; i++)
                {
                    MicroDelay(16);
                    byte st = DlPortReadPortUchar(_cmdPort);
                    if ((st & StatusSettling) != 0) continue;
                    if ((st & StatusAccepted) != 0) return true;
                    if (i == 15) break;
                    MicroDelay(256);
                    DlPortWritePortUchar(port, value);
                }
                return false;
            }

            private bool WaitRead()
            {
                int us = 16;
                while (us < 0x8000)
                {
                    MicroDelay(us);
                    if ((DlPortReadPortUchar(_cmdPort) & StatusDataReady) != 0) return true;
                    us <<= 1;
                }
                return false;
            }

            private void Drain()
            {
                for (int i = 0; i < 16; i++)
                {
                    MicroDelay(16);
                    if ((DlPortReadPortUchar(_cmdPort) & StatusDataReady) == 0) break;
                    DlPortReadPortUchar(_dataPort);
                }
            }

            private byte[] Transact(byte cmd, byte[] args, int readLen)
            {
                if (!SendByte(cmd, _cmdPort)) return null;
                for (int i = 0; i < args.Length; i++)
                {
                    if (!SendByte(args[i], _dataPort)) return null;
                }
                if (readLen >= 0)
                {
                    if (!SendByte((byte)readLen, _dataPort)) return null;
                    byte[] output = new byte[readLen];
                    for (int i = 0; i < readLen; i++)
                    {
                        if (!WaitRead()) return null;
                        output[i] = DlPortReadPortUchar(_dataPort);
                    }
                    Drain();
                    return output;
                }
                Drain();
                return new byte[0];
            }

            private byte[] TryTransact(byte cmd, byte[] args, int readLen)
            {
                lock (_gate)
                {
                    for (int a = 0; a < Retries; a++)
                    {
                        byte[] r = Transact(cmd, args, readLen);
                        if (r != null) return r;
                        Drain();
                        Thread.Sleep(2 * (a + 1));
                    }
                    return null;
                }
            }

            public SmcKeyInfo GetKeyInfo(string key)
            {
                byte[] r = TryTransact(CmdKeyInfo, Encoding.ASCII.GetBytes(key), 6);
                if (r != null && r.Length >= 6 && r[0] > 0)
                {
                    SmcKeyInfo info = new SmcKeyInfo();
                    info.Length = r[0];
                    info.Type = Encoding.ASCII.GetString(r, 1, 4).Trim('\0', ' ');
                    info.Flags = r[5];
                    return info;
                }
                return null;
            }

            public byte[] ReadKey(string key, int length)
            {
                return TryTransact(CmdRead, Encoding.ASCII.GetBytes(key), length);
            }

            public bool WriteKey(string key, byte[] data)
            {
                byte[] keyBytes = Encoding.ASCII.GetBytes(key);
                lock (_gate)
                {
                    for (int a = 0; a < Retries; a++)
                    {
                        bool ok = SendByte(CmdWrite, _cmdPort);
                        if (ok)
                        {
                            for (int i = 0; i < 4 && ok; i++) ok = SendByte(keyBytes[i], _dataPort);
                            if (ok) ok = SendByte((byte)data.Length, _dataPort);
                            for (int i = 0; i < data.Length && ok; i++) ok = SendByte(data[i], _dataPort);
                        }
                        if (ok)
                        {
                            Drain();
                            return true;
                        }
                        Drain();
                        Thread.Sleep(3 * (a + 1));
                    }
                }
                return false;
            }

            public void Dispose() { }
        }

        // =========================================================================
        // 2. Managed MMIO Transport (2018-2020 T2 Intel MacBooks, no /unsafe needed)
        // =========================================================================
        private sealed class MmioTransport : ISmcTransport
        {
            private const int OffData      = 0x00;
            private const int OffKeyName   = 0x78;
            private const int OffDataLen   = 0x7D;
            private const int OffSmcId     = 0x7E;
            private const int OffCmd       = 0x7F;
            private const int OffStatus    = 0x4005;
            private const uint MinSize     = 0x4006;
            private const byte StatusComplete = 0x20;

            private readonly ulong _physical;
            private readonly IntPtr _handle;
            private readonly IntPtr _linear;
            private readonly object _gate = new object();
            private bool _disposed = false;

            public string Name { get { return string.Format("MMIO 0x{0:X}", _physical); } }

            private MmioTransport(ulong physical, IntPtr linear, IntPtr handle)
            {
                _physical = physical;
                _linear = linear;
                _handle = handle;
            }

            public static MmioTransport TryOpen(ulong physicalAddress, uint size)
            {
                if (size < MinSize) return null;
                IntPtr handle;
                IntPtr linear = MapPhysToLin(new IntPtr((long)physicalAddress), size, out handle);
                if (linear == IntPtr.Zero) return null;

                MmioTransport t = new MmioTransport(physicalAddress, linear, handle);
                if (t.Read8(OffStatus) == 0xFF)
                {
                    t.Dispose();
                    return null;
                }
                // Verify LDKN >= 2 (T2 MMIO interface version)
                byte[] ldkn = t.ReadKey("LDKN", 1);
                if (ldkn == null || ldkn.Length < 1 || ldkn[0] < 2)
                {
                    t.Dispose();
                    return null;
                }
                return t;
            }

            private byte Read8(int offset)
            {
                return Marshal.ReadByte(_linear, offset);
            }

            private void Write8(int offset, byte value)
            {
                Marshal.WriteByte(_linear, offset, value);
            }

            private void ClearStatus()
            {
                if (Read8(OffStatus) != 0) Write8(OffStatus, 0);
            }

            private bool WaitComplete()
            {
                int us = 8;
                for (int i = 0; i < 24; i++)
                {
                    if ((Read8(OffStatus) & StatusComplete) != 0) return true;
                    MicroDelay(us);
                    if (i > 9) us <<= 1;
                }
                return false;
            }

            private bool Submit(byte cmd, byte[] keyBytes)
            {
                ClearStatus();
                for (int i = 0; i < 4; i++) Write8(OffKeyName + i, keyBytes[i]);
                Write8(OffSmcId, 0);
                Write8(OffCmd, cmd);
                if (!WaitComplete()) return false;
                return Read8(OffCmd) == 0;
            }

            public SmcKeyInfo GetKeyInfo(string key)
            {
                lock (_gate)
                {
                    if (_disposed) return null;
                    if (!Submit(CmdKeyInfo, Encoding.ASCII.GetBytes(key))) return null;
                    byte[] typeBytes = new byte[4];
                    for (int i = 0; i < 4; i++) typeBytes[i] = Read8(OffData + i);
                    byte len = Read8(OffData + 5);
                    if (len == 0) return null;
                    SmcKeyInfo info = new SmcKeyInfo();
                    info.Length = len;
                    info.Type = Encoding.ASCII.GetString(typeBytes).Trim('\0', ' ');
                    info.Flags = Read8(OffData + 6);
                    return info;
                }
            }

            public byte[] ReadKey(string key, int length)
            {
                lock (_gate)
                {
                    if (_disposed) return null;
                    if (!Submit(CmdRead, Encoding.ASCII.GetBytes(key))) return null;
                    byte remoteLen = Read8(OffDataLen);
                    if (remoteLen != length) return null;
                    byte[] buf = new byte[length];
                    for (int i = 0; i < length; i++) buf[i] = Read8(OffData + i);
                    return buf;
                }
            }

            public bool WriteKey(string key, byte[] data)
            {
                lock (_gate)
                {
                    if (_disposed) return false;
                    ClearStatus();
                    byte[] name = Encoding.ASCII.GetBytes(key);
                    for (int i = 0; i < 4; i++) Write8(OffKeyName + i, name[i]);
                    for (int i = 0; i < data.Length; i++) Write8(OffData + i, data[i]);
                    Write8(OffDataLen, (byte)data.Length);
                    Write8(OffSmcId, 0);
                    Write8(OffCmd, CmdWrite);
                    if (!WaitComplete()) return false;
                    return Read8(OffCmd) == 0;
                }
            }

            public void Dispose()
            {
                lock (_gate)
                {
                    if (_disposed) return;
                    _disposed = true;
                    UnmapPhysicalMemory(_handle, _linear);
                }
            }
        }
    }
}

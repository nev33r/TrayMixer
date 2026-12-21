// TrayMixer — микшер громкости приложений в трее Windows 11 (стиль macOS).
// Сборка: csc /target:winexe /codepage:65001 /r:System.Windows.Forms.dll /r:System.Drawing.dll TrayMixer.cs
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TrayMixer
{
    // ───────────────────────── Core Audio COM ─────────────────────────
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        void GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        void GetCount(out int count);
        void Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        void Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        void OpenPropertyStore(int access, out IPropertyStore store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetState(out int state);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PROPERTYKEY { public Guid fmtid; public int pid; }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct PROPVARIANT { [FieldOffset(0)] public ushort vt; [FieldOffset(8)] public IntPtr p; }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        void GetCount(out int count);
        void GetAt(int index, out PROPERTYKEY key);
        void GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        void GetAudioSessionControl(IntPtr sessionGuid, int flags, out IntPtr ctl);
        void GetSimpleAudioVolume(IntPtr sessionGuid, int flags, out IntPtr vol);
        void GetSessionEnumerator(out IAudioSessionEnumerator en);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        void GetCount(out int count);
        void GetSession(int index, out IAudioSessionControl2 session);
    }

    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        void GetState(out int state);
        void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        void SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid ctx);
        void GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        void SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid ctx);
        void GetGroupingParam(out Guid g);
        void SetGroupingParam(ref Guid g, ref Guid ctx);
        void RegisterAudioSessionNotification(IntPtr n);
        void UnregisterAudioSessionNotification(IntPtr n);
        void GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
        void SetDuckingPreference(bool optOut);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        void SetMasterVolume(float level, ref Guid ctx);
        void GetMasterVolume(out float level);
        void SetMute(bool mute, ref Guid ctx);
        void GetMute(out bool mute);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify(IntPtr n);
        void UnregisterControlChangeNotify(IntPtr n);
        void GetChannelCount(out int c);
        void SetMasterVolumeLevel(float db, ref Guid ctx);
        void SetMasterVolumeLevelScalar(float level, ref Guid ctx);
        void GetMasterVolumeLevel(out float db);
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
        void SetChannelVolumeLevelScalar(uint ch, float level, ref Guid ctx);
        void GetChannelVolumeLevel(uint ch, out float db);
        void GetChannelVolumeLevelScalar(uint ch, out float level);
        void SetMute(bool mute, ref Guid ctx);
        void GetMute(out bool mute);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation
    {
        void GetPeakValue(out float peak);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        void Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
        void GetBufferSize(out uint frames);
        void GetStreamLatency(out long latency);
        void GetCurrentPadding(out uint padding);
        void IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        void GetMixFormat(out IntPtr format);
        void GetDevicePeriod(out long def, out long min);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(IntPtr h);
        void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        void GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devPos, out ulong qpcPos);
        void ReleaseBuffer(uint frames);
        void GetNextPacketSize(out uint frames);
    }

    // Недокументированный, но давно стабильный интерфейс Windows для смены устройства по умолчанию
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr f);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int def, IntPtr f);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr a, IntPtr b);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, int def, IntPtr a, IntPtr b);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr a);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr a);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr a);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr k, IntPtr v);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr k, IntPtr v);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, int visible);
    }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    class PolicyConfigClient { }

    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct PT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] public struct SZ { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte Op, Flags, Alpha, Format; }

        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(PT pt, uint flags);
        [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr mon, int type, out uint dx, out uint dy);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, int[] ids, int count, int flags);
        [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref PT dst, ref SZ size, IntPtr hdcSrc, ref PT src, int key, ref BLEND blend, int flags);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
        [DllImport("ole32.dll")] public static extern int PropVariantClear(ref PROPVARIANT pv);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(int access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int size);
    }

    // ───────────────────────── Громкость ─────────────────────────
    abstract class VolTarget
    {
        protected static Guid Ctx = Guid.NewGuid();
        public abstract float Volume { get; set; }
        public abstract bool Mute { get; set; }
        public abstract float Peak { get; }
        public static float Clamp(float v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }
    }

    class EndpointTarget : VolTarget
    {
        readonly IAudioEndpointVolume ep; readonly IAudioMeterInformation meter;
        public EndpointTarget(IAudioEndpointVolume ep, IAudioMeterInformation meter) { this.ep = ep; this.meter = meter; }
        public override float Volume
        {
            get { try { float v; ep.GetMasterVolumeLevelScalar(out v); return v; } catch { return 0; } }
            set { try { Guid g = Ctx; ep.SetMasterVolumeLevelScalar(Clamp(value), ref g); } catch { } }
        }
        public override bool Mute
        {
            get { try { bool m; ep.GetMute(out m); return m; } catch { return false; } }
            set { try { Guid g = Ctx; ep.SetMute(value, ref g); } catch { } }
        }
        public override float Peak { get { try { float p; meter.GetPeakValue(out p); return p; } catch { return 0; } } }
    }

    class SessionTarget : VolTarget
    {
        public readonly List<ISimpleAudioVolume> Vols = new List<ISimpleAudioVolume>();
        public readonly List<IAudioMeterInformation> Meters = new List<IAudioMeterInformation>();
        public override float Volume
        {
            get { foreach (var v in Vols) { try { float x; v.GetMasterVolume(out x); return x; } catch { } } return 0; }
            set { Guid g = Ctx; foreach (var v in Vols) { try { v.SetMasterVolume(Clamp(value), ref g); } catch { } } }
        }
        public override bool Mute
        {
            get { foreach (var v in Vols) { try { bool m; v.GetMute(out m); return m; } catch { } } return false; }
            set { Guid g = Ctx; foreach (var v in Vols) { try { v.SetMute(value, ref g); } catch { } } }
        }
        public override float Peak
        {
            get
            {
                float max = 0;
                foreach (var m in Meters) { try { float p; m.GetPeakValue(out p); if (p > max) max = p; } catch { } }
                return max;
            }
        }
    }

    class AppInfo { public uint Pid; public bool IsSystem; public string Name; public Image Icon; public SessionTarget Target = new SessionTarget(); }
    class DevInfo { public string Id, Name; public bool IsDefault; public VolTarget Master; public List<AppInfo> Apps = new List<AppInfo>(); }
    class OutputInfo { public string Id, Name; }

    static class AudioScanner
    {
        static readonly IMMDeviceEnumerator en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        static Guid IID_SessMgr2 = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
        static Guid IID_EpVol = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        static Guid IID_Meter = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
        static readonly Dictionary<uint, Tuple<string, Image>> appCache = new Dictionary<uint, Tuple<string, Image>>();
        static Image sysIcon;
        static readonly uint SelfPid = (uint)Process.GetCurrentProcess().Id;

        public static IMMDevice DefaultDevice(out string id)
        {
            id = null;
            try { IMMDevice d; en.GetDefaultAudioEndpoint(0, 1, out d); d.GetId(out id); return d; } catch { return null; }
        }

        public static List<OutputInfo> Outputs()
        {
            var list = new List<OutputInfo>();
            try
            {
                IMMDeviceCollection col; en.EnumAudioEndpoints(0, 1, out col);
                int n; col.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    IMMDevice dev; col.Item(i, out dev);
                    string id; dev.GetId(out id);
                    list.Add(new OutputInfo { Id = id, Name = FriendlyName(dev) });
                }
            }
            catch { }
            return list;
        }

        public static bool SetDefault(string id)
        {
            try
            {
                var pc = (IPolicyConfig)new PolicyConfigClient();
                bool ok = true;
                for (int r = 0; r < 3; r++) ok &= pc.SetDefaultEndpoint(id, r) == 0;
                return ok;
            }
            catch { return false; }
        }

        public static List<DevInfo> Collect(out string signature)
        {
            var list = new List<DevInfo>();
            var sig = new StringBuilder();
            string defId;
            DefaultDevice(out defId);

            IMMDeviceCollection col;
            try { en.EnumAudioEndpoints(0 /*render*/, 1 /*active*/, out col); }
            catch { signature = ""; return list; }
            int n; col.GetCount(out n);
            for (int i = 0; i < n; i++)
            {
                IMMDevice dev; col.Item(i, out dev);
                string id; dev.GetId(out id);
                var di = new DevInfo { Id = id, IsDefault = id == defId };
                try { ReadSessions(dev, di); } catch { }
                bool hasApps = false;
                foreach (var a in di.Apps) if (!a.IsSystem) hasApps = true;
                if (!di.IsDefault && !hasApps) continue;
                di.Name = FriendlyName(dev);
                try
                {
                    object o1, o2;
                    dev.Activate(ref IID_EpVol, 23, IntPtr.Zero, out o1);
                    dev.Activate(ref IID_Meter, 23, IntPtr.Zero, out o2);
                    di.Master = new EndpointTarget((IAudioEndpointVolume)o1, (IAudioMeterInformation)o2);
                }
                catch { continue; }
                di.Apps.Sort((a, b) => a.IsSystem != b.IsSystem ? (a.IsSystem ? 1 : -1) : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
                list.Add(di);
            }
            list.Sort((a, b) => a.IsDefault == b.IsDefault ? 0 : (a.IsDefault ? -1 : 1));
            foreach (var d in list)
            {
                sig.Append(d.Id).Append(d.IsDefault ? "*" : "").Append('|');
                foreach (var a in d.Apps) sig.Append(a.Pid).Append(',');
                sig.Append(';');
            }
            signature = sig.ToString();
            return list;
        }

        static void ReadSessions(IMMDevice dev, DevInfo di)
        {
            object o; dev.Activate(ref IID_SessMgr2, 23, IntPtr.Zero, out o);
            var mgr = (IAudioSessionManager2)o;
            IAudioSessionEnumerator se; mgr.GetSessionEnumerator(out se);
            int cnt; se.GetCount(out cnt);
            var byPid = new Dictionary<uint, AppInfo>();
            for (int i = 0; i < cnt; i++)
            {
                IAudioSessionControl2 c; se.GetSession(i, out c);
                int state; c.GetState(out state);
                if (state == 2) continue; // expired
                uint pid; c.GetProcessId(out pid);
                bool isSys = c.IsSystemSoundsSession() == 0;
                if (!isSys && !ProcessAlive(pid)) continue;
                if (!isSys && pid == SelfPid) continue;   // сам микшер (захват звука для эквалайзера) не показываем
                uint key = isSys ? 0 : pid;
                AppInfo app;
                if (!byPid.TryGetValue(key, out app))
                {
                    app = new AppInfo { Pid = key, IsSystem = isSys };
                    string disp = null; try { c.GetDisplayName(out disp); } catch { }
                    ResolveApp(app, disp);
                    byPid[key] = app;
                    di.Apps.Add(app);
                }
                app.Target.Vols.Add((ISimpleAudioVolume)c);
                try { app.Target.Meters.Add((IAudioMeterInformation)c); } catch { }
            }
        }

        static bool ProcessAlive(uint pid)
        {
            try { using (Process.GetProcessById((int)pid)) return true; }
            catch (ArgumentException) { return false; }
            catch { return true; }
        }

        static void ResolveApp(AppInfo app, string disp)
        {
            if (app.IsSystem)
            {
                if (sysIcon == null) sysIcon = Icons.Glyph("\uEA8F", 64);
                app.Name = "Системные звуки"; app.Icon = sysIcon; return;
            }
            Tuple<string, Image> cached;
            if (appCache.TryGetValue(app.Pid, out cached)) { app.Name = cached.Item1; app.Icon = cached.Item2; return; }

            string path = ExePath(app.Pid), name = null;
            if (!string.IsNullOrWhiteSpace(disp) && !disp.StartsWith("@")) name = disp.Trim();
            if (name == null && path != null)
            {
                try { var f = FileVersionInfo.GetVersionInfo(path); if (!string.IsNullOrWhiteSpace(f.FileDescription)) name = f.FileDescription.Trim(); } catch { }
            }
            if (name == null && path != null) name = Path.GetFileNameWithoutExtension(path);
            if (name == null) { try { using (var p = Process.GetProcessById((int)app.Pid)) name = p.ProcessName; } catch { name = "PID " + app.Pid; } }

            Image img = path != null ? Icons.FromExe(path, 64) : null;
            if (img == null) img = Icons.Glyph("\uE71D", 64);
            app.Name = name; app.Icon = img;
            appCache[app.Pid] = Tuple.Create(name, img);
        }

        static string ExePath(uint pid)
        {
            IntPtr h = Native.OpenProcess(0x1000 /*QUERY_LIMITED_INFORMATION*/, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024); int size = sb.Capacity;
                return Native.QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
            }
            finally { Native.CloseHandle(h); }
        }

        public static string FriendlyName(IMMDevice dev)
        {
            try
            {
                IPropertyStore ps; dev.OpenPropertyStore(0, out ps);
                var key = new PROPERTYKEY { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
                PROPVARIANT pv; ps.GetValue(ref key, out pv);
                string s = pv.vt == 31 ? Marshal.PtrToStringUni(pv.p) : null;
                Native.PropVariantClear(ref pv);
                if (!string.IsNullOrEmpty(s)) return s;
            }
            catch { }
            return "Устройство вывода";
        }
    }

    // ───────────────────────── Спектр общего звука (WASAPI loopback + FFT) ─────────────────────────
    class Spectrum
    {
        const int N = 1024;
        public const int BandCount = 5;
        static readonly float[] Edges = { 40, 160, 500, 1600, 5000, 14000 };
        static Guid IID_Client = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
        static Guid IID_Capture = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");

        IAudioClient client; IAudioCaptureClient cap;
        int channels, bits, rate; bool isFloat;
        readonly float[] ring = new float[N], re = new float[N], im = new float[N], win = new float[N];
        int ringPos;
        float[] fbuf = new float[0]; short[] sbuf = new short[0];
        public readonly float[] Bands = new float[BandCount];
        public string DeviceId { get; private set; }

        public Spectrum() { for (int i = 0; i < N; i++) win[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (N - 1))); }

        public void Start(IMMDevice dev, string id)
        {
            Stop();
            if (dev == null) return;
            try
            {
                object o; dev.Activate(ref IID_Client, 23, IntPtr.Zero, out o);
                client = (IAudioClient)o;
                IntPtr fmt; client.GetMixFormat(out fmt);
                try
                {
                    int tag = (ushort)Marshal.ReadInt16(fmt, 0);
                    channels = Marshal.ReadInt16(fmt, 2);
                    rate = Marshal.ReadInt32(fmt, 4);
                    bits = Marshal.ReadInt16(fmt, 14);
                    isFloat = tag == 3;
                    if (tag == 0xFFFE)
                    {
                        var g = new byte[16]; Marshal.Copy(new IntPtr(fmt.ToInt64() + 24), g, 0, 16);
                        isFloat = new Guid(g) == new Guid("00000003-0000-0010-8000-00aa00389b71");
                    }
                    client.Initialize(0, 0x00020000 /*LOOPBACK*/, 2000000, 0, fmt, IntPtr.Zero);
                }
                finally { Marshal.FreeCoTaskMem(fmt); }
                object c; client.GetService(ref IID_Capture, out c);
                cap = (IAudioCaptureClient)c;
                client.Start();
                DeviceId = id;
            }
            catch { Stop(); }
        }

        public void Stop()
        {
            if (client != null) { try { client.Stop(); } catch { } }
            client = null; cap = null; DeviceId = null;
            Array.Clear(ring, 0, N);
            for (int i = 0; i < BandCount; i++) Bands[i] = 0;
        }

        public void Poll()
        {
            bool got = false;
            if (cap != null)
            {
                try
                {
                    uint packet; cap.GetNextPacketSize(out packet);
                    while (packet > 0)
                    {
                        IntPtr data; uint frames, flags; ulong a, b;
                        cap.GetBuffer(out data, out frames, out flags, out a, out b);
                        int n = (int)frames * channels;
                        bool silent = (flags & 2) != 0 || channels == 0;
                        if (!silent && isFloat && bits == 32)
                        {
                            if (fbuf.Length < n) fbuf = new float[n];
                            Marshal.Copy(data, fbuf, 0, n);
                            for (int f = 0; f < frames; f++) { float s = 0; for (int ch = 0; ch < channels; ch++) s += fbuf[f * channels + ch]; Push(s / channels); }
                        }
                        else if (!silent && !isFloat && bits == 16)
                        {
                            if (sbuf.Length < n) sbuf = new short[n];
                            Marshal.Copy(data, sbuf, 0, n);
                            for (int f = 0; f < frames; f++) { float s = 0; for (int ch = 0; ch < channels; ch++) s += sbuf[f * channels + ch] / 32768f; Push(s / channels); }
                        }
                        else for (int f = 0; f < frames; f++) Push(0);
                        cap.ReleaseBuffer(frames);
                        got = true;
                        cap.GetNextPacketSize(out packet);
                    }
                }
                catch { Stop(); }
            }
            if (!got) { Array.Clear(ring, 0, N); for (int i = 0; i < BandCount; i++) Bands[i] *= 0.8f; return; }
            Compute();
        }

        void Push(float s) { ring[ringPos] = s; ringPos = (ringPos + 1) % N; }

        void Compute()
        {
            for (int i = 0; i < N; i++) { re[i] = ring[(ringPos + i) % N] * win[i]; im[i] = 0; }
            FFT(re, im);
            float binHz = rate / (float)N;
            for (int b = 0; b < BandCount; b++)
            {
                int lo = Math.Max(1, (int)(Edges[b] / binHz)), hi = Math.Min(N / 2, Math.Max(lo + 1, (int)(Edges[b + 1] / binHz)));
                float sum = 0;
                for (int k = lo; k < hi; k++) sum += (float)Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
                float amp = sum / (hi - lo) * 4f / N;
                float db = 20f * (float)Math.Log10(amp + 1e-9f);
                float v = Math.Max(0, Math.Min(1, (db + 70f) / 55f));
                Bands[b] = v > Bands[b] ? Bands[b] * 0.35f + v * 0.65f : Bands[b] * 0.8f + v * 0.2f;
            }
        }

        static void FFT(float[] re, float[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { float t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2 * Math.PI / len;
                float wr = (float)Math.Cos(ang), wi = (float)Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    float cr = 1, ci = 0;
                    for (int k = 0; k < len / 2; k++)
                    {
                        int a = i + k, b = a + len / 2;
                        float xr = re[b] * cr - im[b] * ci, xi = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - xr; im[b] = im[a] - xi; re[a] += xr; im[a] += xi;
                        float t = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = t;
                    }
                }
            }
        }
    }

    // ───────────────────────── Тема ─────────────────────────
    static class Theme
    {
        public static float Scale = 1f;
        public static int S(float v) { return (int)Math.Round(v * Scale); }
        public static string UiFont = "Segoe UI";

        public static void Load()
        {
            using (var f = new Font("Segoe UI Variable Text", 10)) if (f.Name == "Segoe UI Variable Text") UiFont = "Segoe UI Variable Text";
        }

        // шрифт в пикселях: не зависит от DPI растрового холста, масштабируется вручную
        public static Font F(float pt, bool semibold)
        {
            float px = pt * 96f / 72f * Scale;
            if (semibold)
            {
                string n = UiFont == "Segoe UI" ? "Segoe UI Semibold" : "Segoe UI Variable Text Semibold";
                var f = new Font(n, px, GraphicsUnit.Pixel);
                if (f.Name == n) return f;
                f.Dispose();
                return new Font(UiFont, px, FontStyle.Bold, GraphicsUnit.Pixel);
            }
            return new Font(UiFont, px, GraphicsUnit.Pixel);
        }

        public static bool AppsLight()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return k != null && Convert.ToInt32(k.GetValue("AppsUseLightTheme", 0)) == 1;
            }
            catch { return false; }
        }
    }

    class Pal
    {
        public bool Light;
        public Color Bg, Edge, Text, Sub, Faint, Line, Track, Fill, FillMute, Hover, Accent, Eq;

        public static Pal Dark()
        {
            return new Pal
            {
                Light = false,
                Bg = Color.FromArgb(255, 30, 30, 32), Edge = Color.FromArgb(28, 255, 255, 255),
                Text = Color.FromArgb(240, 255, 255, 255), Sub = Color.FromArgb(130, 255, 255, 255), Faint = Color.FromArgb(80, 255, 255, 255),
                Line = Color.FromArgb(18, 255, 255, 255),
                Track = Color.FromArgb(34, 255, 255, 255), Fill = Color.FromArgb(240, 255, 255, 255), FillMute = Color.FromArgb(70, 255, 255, 255),
                Hover = Color.FromArgb(10, 255, 255, 255), Accent = Color.FromArgb(10, 132, 255), Eq = Color.FromArgb(200, 255, 255, 255)
            };
        }

        public static Pal LightPal()
        {
            return new Pal
            {
                Light = true,
                Bg = Color.FromArgb(255, 246, 246, 248), Edge = Color.FromArgb(30, 0, 0, 0),
                Text = Color.FromArgb(230, 0, 0, 0), Sub = Color.FromArgb(120, 0, 0, 0), Faint = Color.FromArgb(70, 0, 0, 0),
                Line = Color.FromArgb(16, 0, 0, 0),
                Track = Color.FromArgb(26, 0, 0, 0), Fill = Color.FromArgb(220, 0, 0, 0), FillMute = Color.FromArgb(60, 0, 0, 0),
                Hover = Color.FromArgb(9, 0, 0, 0), Accent = Color.FromArgb(0, 122, 255), Eq = Color.FromArgb(170, 0, 0, 0)
            };
        }
    }

    static class Icons
    {
        static string iconFont;
        public static string IconFont
        {
            get
            {
                if (iconFont == null)
                {
                    using (var f = new Font("Segoe Fluent Icons", 10)) iconFont = f.Name == "Segoe Fluent Icons" ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
                }
                return iconFont;
            }
        }

        public static Image Glyph(string ch, int size)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            using (var f = new Font(IconFont, size * 0.62f, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(Color.White))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.DrawString(ch, f, b, new RectangleF(0, 0, size, size), sf);
            }
            return bmp;
        }

        // значок программы в высоком разрешении (чёткий на любом масштабе)
        public static Image FromExe(string path, int size)
        {
            try
            {
                var h = new IntPtr[1]; var ids = new int[1];
                if (Native.PrivateExtractIcons(path, 0, size, size, h, ids, 1, 0) > 0 && h[0] != IntPtr.Zero)
                {
                    try { using (var ic = Icon.FromHandle(h[0])) return new Bitmap(ic.ToBitmap()); }
                    finally { Native.DestroyIcon(h[0]); }
                }
            }
            catch { }
            try { using (var ic = Icon.ExtractAssociatedIcon(path)) return ic.ToBitmap(); } catch { }
            return null;
        }

        public static void DrawGlyph(Graphics g, string ch, RectangleF r, float px, Color c)
        {
            using (var f = new Font(IconFont, px, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(c))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(ch, f, b, r, sf);
        }

        // Иконка трея: пять скруглённых полосок эквалайзера
        public static Icon TrayIcon()
        {
            bool light = false;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    light = k != null && Convert.ToInt32(k.GetValue("SystemUsesLightTheme", 0)) == 1;
            }
            catch { }
            int sz = Math.Max(16, Theme.S(16)) * 2;
            using (var bmp = new Bitmap(sz, sz))
            {
                using (var g = Graphics.FromImage(bmp))
                using (var br = new SolidBrush(light ? Color.FromArgb(30, 30, 30) : Color.White))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    float[] h = { 0.45f, 0.85f, 0.6f, 1.0f, 0.35f };
                    float bw = sz / 7f, gap = (sz - bw * 5) / 4f;
                    for (int i = 0; i < 5; i++)
                    {
                        float bh = sz * 0.9f * h[i], x = i * (bw + gap), y = sz - bh - sz * 0.05f;
                        using (var p = Rounded(new RectangleF(x, y, bw, bh), bw / 2)) g.FillPath(br, p);
                    }
                }
                IntPtr hi = bmp.GetHicon();
                var ico = (Icon)Icon.FromHandle(hi).Clone();
                Native.DestroyIcon(hi);
                return ico;
            }
        }

        public static GraphicsPath Rounded(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static Bitmap Blur(Bitmap src, int factor)
        {
            int w = Math.Max(1, src.Width / factor), h = Math.Max(1, src.Height / factor);
            var outb = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
            using (var small = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(src, 0, 0, w, h);
                }
                using (var g = Graphics.FromImage(outb))
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(small, new Rectangle(0, 0, src.Width, src.Height), 0, 0, w, h, GraphicsUnit.Pixel, ia);
                }
            }
            return outb;
        }

        public static string DeviceGlyph(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (n.Contains("head") || n.Contains("науш") || n.Contains("airpods") || n.Contains("buds") || n.Contains("гарнит")) return "\uE7F6";
            if (n.Contains("monitor") || n.Contains("hdmi") || n.Contains("display") || n.Contains("nvidia") || n.Contains(" tv") || n.Contains("монитор")) return "\uE7F4";
            return "\uE7F5";
        }
    }

    // ───────────────────────── Всплывающая панель (минимализм) ─────────────────────────
    class El
    {
        public const int Label = 1, Slider = 2, AppIcon = 3, Eq = 4, Pct = 5, Footer = 6, Row = 7,
                         DevToggle = 8, DevItem = 9, Empty = 10, MasterEq = 11, Line = 12, MuteBtn = 13;
        public int Kind; public Rectangle R; public string Text, Key, Id; public Font Font; public bool Sub, Check;
        public VolTarget T; public Image Img;
    }

    class MixerForm : Form
    {
        readonly List<El> els = new List<El>();
        readonly Dictionary<VolTarget, float> peaks = new Dictionary<VolTarget, float>();
        readonly Dictionary<VolTarget, float> shown = new Dictionary<VolTarget, float>();
        readonly Dictionary<string, DateTime> appear = new Dictionary<string, DateTime>();
        readonly System.Windows.Forms.Timer frameTimer = new System.Windows.Forms.Timer { Interval = 30 };
        readonly System.Windows.Forms.Timer scanTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        readonly Spectrum spec = new Spectrum();
        List<DevInfo> devs = new List<DevInfo>();
        List<OutputInfo> outputs = new List<OutputInfo>();
        string lastSig = "";
        Font fTitle, fSub, fSec, fName, fPct;
        Pal pal = Pal.Dark();

        int PW, SH;
        int contentH, visH, maxH, panelX, scrollTarget;
        float animH, scroll;
        Rectangle wa;
        Bitmap shadowCache, bgCache;
        int bgH = -1;
        public Bitmap LastFrame;
        int anim; DateTime animStart;   // 1 — открытие, 2 — закрытие
        El hover, drag;
        float phase;
        bool devExpanded, firstLayout;
        public bool? ForceLight;
        public bool ExpandDevices;

        public bool IsClosing { get { return anim == 2; } }

        public MixerForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            MakeMetrics();
            frameTimer.Tick += delegate { Tick(); };
            scanTimer.Tick += delegate { Rescan(false); };
        }

        void MakeMetrics()
        {
            PW = Theme.S(340); SH = Theme.S(24);
            fTitle = Theme.F(12.5f, true);
            fSub = Theme.F(9f, false);
            fSec = Theme.F(8.5f, true);
            fName = Theme.F(9.5f, false);
            fPct = Theme.F(9f, false);
            bgH = -1;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80000 /*LAYERED*/ | 0x80 /*TOOLWINDOW*/ | 0x8 /*TOPMOST*/;
                return cp;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) { frameTimer.Start(); scanTimer.Start(); }
            else { frameTimer.Stop(); scanTimer.Stop(); spec.Stop(); drag = null; hover = null; anim = 0; }
        }

        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Escape) CloseAnimated(); }

        // ── показ / скрытие ──
        public void ShowPopup()
        {
            UpdateDpi();
            pal = (ForceLight.HasValue ? ForceLight.Value : Theme.AppsLight()) ? Pal.LightPal() : Pal.Dark();
            bgH = -1;
            wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            maxH = (int)(wa.Height * 0.85);
            panelX = Math.Min(Math.Max(wa.Left + Theme.S(12), Cursor.Position.X - PW / 2), wa.Right - PW - Theme.S(12));
            devExpanded = ExpandDevices; scroll = 0; scrollTarget = 0;

            string sig;
            devs = AudioScanner.Collect(out sig);
            lastSig = sig;
            outputs = AudioScanner.Outputs();
            appear.Clear(); shown.Clear(); peaks.Clear();
            firstLayout = true;
            DoLayout();
            firstLayout = false;
            animH = visH;
            StartSpectrum();
            anim = 1; animStart = DateTime.Now;
            Render();
            Show();
            Activate();
            Native.SetForegroundWindow(Handle);
        }

        public void CloseAnimated()
        {
            if (!Visible || anim == 2) return;
            anim = 2; animStart = DateTime.Now;
            drag = null; Capture = false;
        }

        void UpdateDpi()
        {
            float s = Theme.Scale;
            try
            {
                var pt = new Native.PT { x = Cursor.Position.X, y = Cursor.Position.Y };
                uint dx, dy;
                if (Native.GetDpiForMonitor(Native.MonitorFromPoint(pt, 2), 0, out dx, out dy) == 0) s = dx / 96f;
            }
            catch { }
            if (Math.Abs(s - Theme.Scale) > 0.01f) { Theme.Scale = s; MakeMetrics(); }
        }

        void StartSpectrum()
        {
            string id; var dev = AudioScanner.DefaultDevice(out id);
            if (id != spec.DeviceId) spec.Start(dev, id);
        }

        void Rescan(bool force)
        {
            if (drag != null || anim == 2) return;
            string sig;
            var d = AudioScanner.Collect(out sig);
            if (!force && sig == lastSig) return;
            lastSig = sig; devs = d;
            outputs = AudioScanner.Outputs();
            StartSpectrum();
            DoLayout();
        }

        // ── раскладка ──
        void DoLayout()
        {
            els.Clear();
            int pad = Theme.S(20), x0 = pad, x1 = PW - pad, y = Theme.S(18);
            int pctW = Theme.S(44);

            if (devs.Count == 0)
            {
                els.Add(new El { Kind = El.Empty, Text = "Нет устройств вывода", R = new Rectangle(0, y, PW, Theme.S(64)) });
                y += Theme.S(64);
            }

            for (int i = 0; i < devs.Count; i++)
            {
                var d = devs[i];
                if (i > 0) { els.Add(new El { Kind = El.Line, R = new Rectangle(x0, y + Theme.S(8), x1 - x0, 1) }); y += Theme.S(20); }

                // заголовок + общая громкость
                els.Add(new El { Kind = El.Label, Text = i == 0 ? "Звук" : d.Name, Font = i == 0 ? fTitle : fName, R = new Rectangle(x0, y, x1 - x0 - Theme.S(40), Theme.S(24)) });
                if (i == 0) els.Add(new El { Kind = El.MasterEq, T = d.Master, R = new Rectangle(x1 - Theme.S(26), y + Theme.S(6), Theme.S(26), Theme.S(14)) });
                y += Theme.S(24) + Theme.S(12);

                int mh = Theme.S(28);
                els.Add(new El { Kind = El.MuteBtn, T = d.Master, R = new Rectangle(x0 - Theme.S(4), y, mh, mh) });
                els.Add(new El { Kind = El.Slider, T = d.Master, R = new Rectangle(x0 + Theme.S(34), y + mh / 2 - Theme.S(2), x1 - pctW - Theme.S(8) - (x0 + Theme.S(34)), Theme.S(4)) });
                els.Add(new El { Kind = El.Pct, T = d.Master, Font = fPct, R = new Rectangle(x1 - pctW, y, pctW, mh) });
                y += mh + Theme.S(6);

                if (i == 0)
                {
                    els.Add(new El { Kind = El.DevToggle, Text = d.Name, Font = fSub, R = new Rectangle(x0 - Theme.S(8), y, x1 - x0 + Theme.S(16), Theme.S(30)) });
                    y += Theme.S(30);
                    if (devExpanded)
                    {
                        foreach (var o in outputs)
                        {
                            els.Add(new El { Kind = El.DevItem, Id = o.Id, Text = o.Name, Check = o.Id == d.Id, Font = fName, Key = "out/" + o.Id, R = new Rectangle(x0 - Theme.S(8), y, x1 - x0 + Theme.S(16), Theme.S(32)) });
                            y += Theme.S(32);
                        }
                        y += Theme.S(4);
                    }
                }

                // приложения
                els.Add(new El { Kind = El.Line, R = new Rectangle(x0, y + Theme.S(10), x1 - x0, 1) });
                y += Theme.S(24);
                els.Add(new El { Kind = El.Label, Text = "ПРИЛОЖЕНИЯ", Font = fSec, Sub = true, R = new Rectangle(x0, y, x1 - x0, Theme.S(16)) });
                y += Theme.S(16) + Theme.S(6);

                bool any = false; foreach (var a in d.Apps) if (!a.IsSystem) any = true;
                if (!any)
                {
                    els.Add(new El { Kind = El.Empty, Text = "Сейчас тихо", R = new Rectangle(0, y, PW, Theme.S(44)) });
                    y += Theme.S(44);
                }
                foreach (var a in d.Apps)
                {
                    string key = d.Id + "/" + a.Pid;
                    int rh = Theme.S(52), isz = Theme.S(22);
                    els.Add(new El { Kind = El.Row, Key = key, T = a.Target, R = new Rectangle(x0 - Theme.S(8), y, x1 - x0 + Theme.S(16), rh) });
                    els.Add(new El { Kind = El.AppIcon, Key = key, T = a.Target, Img = a.Icon, Sub = a.IsSystem, R = new Rectangle(x0, y + Theme.S(15), isz, isz) });
                    int lx = x0 + isz + Theme.S(14);
                    int nameW = x1 - pctW - Theme.S(28) - lx;
                    int nw = Math.Min(nameW, TextRenderer.MeasureText(a.Name, fName).Width);
                    els.Add(new El { Kind = El.Label, Key = key, Text = a.Name, Font = fName, T = a.Target, R = new Rectangle(lx, y + Theme.S(6), nameW, Theme.S(20)) });
                    els.Add(new El { Kind = El.Eq, Key = key, T = a.Target, R = new Rectangle(lx + nw + Theme.S(2), y + Theme.S(11), Theme.S(11), Theme.S(10)) });
                    els.Add(new El { Kind = El.Pct, Key = key, T = a.Target, Font = fPct, R = new Rectangle(x1 - pctW - Theme.S(20), y + Theme.S(6), pctW + Theme.S(20), Theme.S(20)) });
                    els.Add(new El { Kind = El.Slider, Key = key, T = a.Target, R = new Rectangle(lx, y + Theme.S(34), x1 - lx, Theme.S(4)) });
                    y += rh;
                }
                y += Theme.S(6);
            }

            els.Add(new El { Kind = El.Line, R = new Rectangle(x0, y + Theme.S(4), x1 - x0, 1) });
            y += Theme.S(8);
            els.Add(new El { Kind = El.Footer, Text = "Параметры звука", Font = fSub, R = new Rectangle(x0 - Theme.S(8), y, x1 - x0 + Theme.S(16), Theme.S(34)) });
            y += Theme.S(34) + Theme.S(10);

            contentH = y;
            visH = Math.Min(contentH, maxH);
            scrollTarget = Math.Max(0, Math.Min(scrollTarget, contentH - visH));

            foreach (var e in els)
                if (e.Key != null && !appear.ContainsKey(e.Key)) appear[e.Key] = firstLayout ? DateTime.MinValue : DateTime.Now;
        }

        // ── фон: однотонная панель + мягкая тень ──
        void EnsureBackground(int h)
        {
            if (bgH == h && bgCache != null) return;
            int W = PW + 2 * SH, H = h + 2 * SH; float R = Theme.S(14);
            var panel = new RectangleF(SH, SH, PW, h);
            if (shadowCache != null) shadowCache.Dispose();
            using (var sh = new Bitmap(W, H, PixelFormat.Format32bppArgb))
            {
                using (var sg = Graphics.FromImage(sh))
                using (var p = Icons.Rounded(new RectangleF(SH, SH + Theme.S(6), PW, h), R))
                using (var b = new SolidBrush(Color.FromArgb(pal.Light ? 60 : 120, 0, 0, 0)))
                { sg.SmoothingMode = SmoothingMode.AntiAlias; sg.FillPath(b, p); }
                shadowCache = Icons.Blur(sh, Math.Max(4, SH / 3));
            }
            if (bgCache != null) bgCache.Dispose();
            bgCache = new Bitmap(W, H, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bgCache))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawImage(shadowCache, 0, 0);
                using (var p = Icons.Rounded(panel, R)) using (var b = new SolidBrush(pal.Bg)) g.FillPath(b, p);
                using (var pen = new Pen(pal.Edge, 1f))
                using (var ep = Icons.Rounded(new RectangleF(panel.X + 0.5f, panel.Y + 0.5f, panel.Width - 1, panel.Height - 1), R))
                    g.DrawPath(pen, ep);
            }
            bgH = h;
        }

        // ── кадр ──
        void Tick()
        {
            phase += 0.33f;
            foreach (var e in els)
            {
                if (e.Kind == El.Eq)
                {
                    float old; peaks.TryGetValue(e.T, out old);
                    float np = Math.Max(e.T.Peak, old * 0.85f);
                    peaks[e.T] = np < 0.004f ? 0 : np;
                }
                else if (e.Kind == El.Slider)
                {
                    float v = e.T.Mute ? 0 : e.T.Volume, s;
                    if (!shown.TryGetValue(e.T, out s) || (drag != null && drag.T == e.T)) s = v;
                    else { s += (v - s) * 0.3f; if (Math.Abs(v - s) < 0.002f) s = v; }
                    shown[e.T] = s;
                }
            }
            spec.Poll();
            animH += (visH - animH) * 0.3f; if (Math.Abs(visH - animH) < 0.6f) animH = visH;
            scroll += (scrollTarget - scroll) * 0.3f; if (Math.Abs(scrollTarget - scroll) < 0.6f) scroll = scrollTarget;
            Render();
        }

        static float Ease(double t) { t = Math.Max(0, Math.Min(1, t)); return (float)(1 - Math.Pow(1 - t, 3)); }

        float AppearAlpha(string key)
        {
            if (key == null) return 1;
            DateTime t; if (!appear.TryGetValue(key, out t)) return 1;
            return Ease((DateTime.Now - t).TotalMilliseconds / 260);
        }

        void Render()
        {
            if (!IsHandleCreated) return;
            int h = (int)Math.Ceiling(animH);
            EnsureBackground(h);
            int W = bgCache.Width, H = bgCache.Height;

            float alpha = 1, slide = 0;
            double ms = (DateTime.Now - animStart).TotalMilliseconds;
            if (anim == 1) { float e = Ease(ms / 200); alpha = e; slide = (1 - e) * Theme.S(10); if (ms >= 200) anim = 0; }
            else if (anim == 2) { float e = Ease(ms / 140); alpha = 1 - e; slide = e * Theme.S(8); if (ms >= 140) { anim = 0; Hide(); return; } }

            var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.DrawImage(bgCache, 0, 0);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (var clip = Icons.Rounded(new RectangleF(SH, SH, PW, h), Theme.S(14))) g.SetClip(clip);
                g.TranslateTransform(SH, SH - scroll);
                foreach (var e in els) DrawEl(g, e, AppearAlpha(e.Key));
                g.ResetTransform();
                g.ResetClip();
                if (contentH > h) DrawScrollbar(g, h);
            }
            if (LastFrame != null) LastFrame.Dispose();
            LastFrame = bmp;
            var pos = new Point(panelX - SH, wa.Bottom - Theme.S(12) - h - SH + (int)slide);
            Push(bmp, pos, (byte)Math.Round(255 * alpha));
        }

        void DrawScrollbar(Graphics g, int h)
        {
            float trackH = h - Theme.S(24);
            float bh = Math.Max(Theme.S(32), trackH * h / contentH);
            float y = SH + Theme.S(12) + (trackH - bh) * scroll / Math.Max(1, contentH - h);
            using (var p = Icons.Rounded(new RectangleF(SH + PW - Theme.S(6), y, Theme.S(3), bh), Theme.S(1.5f)))
            using (var b = new SolidBrush(pal.Faint)) g.FillPath(b, p);
        }

        static readonly StringFormat LeftFmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Center };
        static readonly StringFormat RightFmt = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
        static readonly StringFormat CenterFmt = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        static Color A(Color c, float f) { return Color.FromArgb(Math.Max(0, Math.Min(255, (int)(c.A * f))), c); }

        bool IsHot(El e) { return (hover != null && hover == e) || (drag != null && drag == e); }
        bool RowHot(string key) { return key != null && ((hover != null && hover.Key == key) || (drag != null && drag.Key == key)); }

        static string VolGlyph(bool mute, float vol)
        {
            return mute ? "\uE74F" : (vol < 0.01f ? "\uE992" : vol < 0.34f ? "\uE993" : vol < 0.67f ? "\uE994" : "\uE995");
        }

        void DrawEl(Graphics g, El e, float f)
        {
            switch (e.Kind)
            {
                case El.Line:
                    using (var b = new SolidBrush(pal.Line)) g.FillRectangle(b, e.R);
                    break;

                case El.Row:
                    if (RowHot(e.Key))
                        using (var p = Icons.Rounded(e.R, Theme.S(8))) using (var b = new SolidBrush(A(pal.Hover, f))) g.FillPath(b, p);
                    break;

                case El.Label:
                    {
                        Color c = e.Sub || (e.T != null && e.T.Mute) ? pal.Sub : pal.Text;
                        using (var b = new SolidBrush(A(c, f))) g.DrawString(e.Text, e.Font, b, e.R, LeftFmt);
                    }
                    break;

                case El.AppIcon:
                    if (e.Img != null)
                    {
                        var cm = new ColorMatrix { Matrix33 = f * (e.T.Mute ? 0.35f : 1f) };
                        if (e.Sub && pal.Light) { cm.Matrix00 = cm.Matrix11 = cm.Matrix22 = 0.3f; }
                        using (var ia = new ImageAttributes()) { ia.SetColorMatrix(cm); g.DrawImage(e.Img, e.R, 0, 0, e.Img.Width, e.Img.Height, GraphicsUnit.Pixel, ia); }
                    }
                    break;

                case El.MuteBtn:
                    {
                        if (IsHot(e)) using (var p = Icons.Rounded(e.R, Theme.S(6))) using (var b = new SolidBrush(pal.Hover)) g.FillPath(b, p);
                        float vol; if (!shown.TryGetValue(e.T, out vol)) vol = e.T.Volume;
                        Icons.DrawGlyph(g, VolGlyph(e.T.Mute, vol), e.R, Theme.S(16), e.T.Mute ? pal.Sub : pal.Text);
                    }
                    break;

                case El.Pct:
                    {
                        string s = e.T.Mute ? "Без звука" : ((int)Math.Round(e.T.Volume * 100)).ToString();
                        using (var b = new SolidBrush(A(pal.Sub, f))) g.DrawString(s, e.Font, b, e.R, RightFmt);
                    }
                    break;

                case El.Eq: DrawEq(g, e, f); break;
                case El.MasterEq: DrawMasterEq(g, e); break;
                case El.Slider: DrawSlider(g, e, f); break;

                case El.DevToggle:
                    {
                        if (IsHot(e)) using (var p = Icons.Rounded(e.R, Theme.S(8))) using (var b = new SolidBrush(pal.Hover)) g.FillPath(b, p);
                        var tr = new Rectangle(e.R.X + Theme.S(8), e.R.Y, e.R.Width - Theme.S(40), e.R.Height);
                        using (var b = new SolidBrush(pal.Sub)) g.DrawString(e.Text, e.Font, b, tr, LeftFmt);
                        Icons.DrawGlyph(g, devExpanded ? "\uE70E" : "\uE70D", new RectangleF(e.R.Right - Theme.S(30), e.R.Y, Theme.S(22), e.R.Height), Theme.S(10), pal.Sub);
                    }
                    break;

                case El.DevItem:
                    {
                        if (IsHot(e)) using (var p = Icons.Rounded(e.R, Theme.S(8))) using (var b = new SolidBrush(A(pal.Hover, f))) g.FillPath(b, p);
                        var tr = new Rectangle(e.R.X + Theme.S(8), e.R.Y, e.R.Width - Theme.S(44), e.R.Height);
                        using (var b = new SolidBrush(A(e.Check ? pal.Text : pal.Sub, f))) g.DrawString(e.Text, e.Font, b, tr, LeftFmt);
                        if (e.Check) Icons.DrawGlyph(g, "\uE73E", new RectangleF(e.R.Right - Theme.S(30), e.R.Y, Theme.S(22), e.R.Height), Theme.S(12), A(pal.Accent, f));
                    }
                    break;

                case El.Empty:
                    using (var b = new SolidBrush(pal.Sub)) g.DrawString(e.Text, fName, b, e.R, CenterFmt);
                    break;

                case El.Footer:
                    {
                        if (IsHot(e)) using (var p = Icons.Rounded(e.R, Theme.S(8))) using (var b = new SolidBrush(pal.Hover)) g.FillPath(b, p);
                        Color c = IsHot(e) ? pal.Text : pal.Sub;
                        using (var b = new SolidBrush(c))
                            g.DrawString(e.Text, e.Font, b, new Rectangle(e.R.X + Theme.S(8), e.R.Y, e.R.Width - Theme.S(40), e.R.Height), LeftFmt);
                        Icons.DrawGlyph(g, "\uE76C", new RectangleF(e.R.Right - Theme.S(30), e.R.Y, Theme.S(22), e.R.Height), Theme.S(10), c);
                    }
                    break;
            }
        }

        void DrawEq(Graphics g, El e, float f)
        {
            float pk; peaks.TryGetValue(e.T, out pk);
            if (pk <= 0 || e.T.Mute) return;
            float bw = e.R.Width / 4.5f, gap = (e.R.Width - bw * 3) / 2f;
            float[] k = { 0.75f, 1.0f, 0.6f };
            using (var b = new SolidBrush(A(pal.Eq, f)))
                for (int i = 0; i < 3; i++)
                {
                    float wob = 0.55f + 0.45f * (float)Math.Abs(Math.Sin(phase * (1.1f + i * 0.37f) + i * 1.7f));
                    float h = Math.Max(bw, e.R.Height * Math.Min(1f, (float)Math.Sqrt(pk) * 1.3f * k[i] * wob));
                    using (var p = Icons.Rounded(new RectangleF(e.R.X + i * (bw + gap), e.R.Bottom - h, bw, h), bw / 2)) g.FillPath(b, p);
                }
        }

        // настоящий спектр общего звука: 5 полос от низов к верхам
        void DrawMasterEq(Graphics g, El e)
        {
            float max = 0; foreach (var v in spec.Bands) max = Math.Max(max, v);
            if (max < 0.03f || e.T.Mute) return;
            int n = Spectrum.BandCount;
            float bw = e.R.Width / (n * 1.7f), gap = (e.R.Width - bw * n) / (n - 1);
            using (var b = new SolidBrush(pal.Eq))
                for (int i = 0; i < n; i++)
                {
                    float h = Math.Max(bw, e.R.Height * Math.Min(1f, spec.Bands[i]));
                    using (var p = Icons.Rounded(new RectangleF(e.R.X + i * (bw + gap), e.R.Bottom - h, bw, h), bw / 2)) g.FillPath(b, p);
                }
        }

        // тонкий ползунок: дорожка и заливка, при наведении становится чуть толще
        void DrawSlider(Graphics g, El e, float f)
        {
            bool mute = e.T.Mute, hot = IsHot(e) || RowHot(e.Key);
            float vol; if (!shown.TryGetValue(e.T, out vol)) vol = mute ? 0 : e.T.Volume;
            float th = hot ? Theme.S(6) : Theme.S(4);
            var r = new RectangleF(e.R.X, e.R.Y + e.R.Height / 2f - th / 2f, e.R.Width, th);
            using (var p = Icons.Rounded(r, th / 2)) using (var b = new SolidBrush(A(pal.Track, f))) g.FillPath(b, p);
            float fw = Math.Max(th, vol * r.Width);
            if (vol > 0.001f)
                using (var p = Icons.Rounded(new RectangleF(r.X, r.Y, fw, th), th / 2))
                using (var b = new SolidBrush(A(mute ? pal.FillMute : pal.Fill, f))) g.FillPath(b, p);
        }

        // ── вывод слоя на экран ──
        void Push(Bitmap bmp, Point pos, byte alpha)
        {
            IntPtr screenDc = Native.GetDC(IntPtr.Zero), memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBmp = bmp.GetHbitmap(Color.FromArgb(0)), old = Native.SelectObject(memDc, hBmp);
            try
            {
                var size = new Native.SZ { cx = bmp.Width, cy = bmp.Height };
                var src = new Native.PT(); var dst = new Native.PT { x = pos.X, y = pos.Y };
                var bl = new Native.BLEND { Op = 0, Flags = 0, Alpha = alpha, Format = 1 };
                Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref bl, 2);
            }
            finally
            {
                Native.SelectObject(memDc, old); Native.DeleteObject(hBmp);
                Native.DeleteDC(memDc); Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        // ── мышь ──
        Point ToContent(Point p) { return new Point(p.X - SH, p.Y - SH + (int)Math.Round(scroll)); }

        El HitTest(Point client)
        {
            if (client.X < SH || client.Y < SH || client.X > SH + PW || client.Y > SH + animH) return null;
            var p = ToContent(client);
            El row = null;
            for (int i = els.Count - 1; i >= 0; i--)
            {
                var e = els[i];
                var r = e.R;
                switch (e.Kind)
                {
                    case El.Slider: r.Inflate(Theme.S(6), Theme.S(10)); if (r.Contains(p)) return e; break;
                    case El.Footer: case El.AppIcon: case El.DevToggle: case El.DevItem: case El.MuteBtn: if (r.Contains(p)) return e; break;
                    case El.Row: if (row == null && r.Contains(p)) row = e; break;
                }
            }
            return row;
        }

        void SetFromX(El e, int clientX)
        {
            float v = VolTarget.Clamp((clientX - SH - e.R.X) / (float)e.R.Width);
            e.T.Volume = v;
            if (e.T.Mute) e.T.Mute = false;
            shown[e.T] = v;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || anim == 2) return;
            var el = HitTest(e.Location);
            if (el == null) return;
            switch (el.Kind)
            {
                case El.AppIcon: case El.MuteBtn: el.T.Mute = !el.T.Mute; break;
                case El.Footer: CloseAnimated(); try { Process.Start("ms-settings:apps-volume"); } catch { } break;
                case El.DevToggle: devExpanded = !devExpanded; if (devExpanded) outputs = AudioScanner.Outputs(); DoLayout(); break;
                case El.DevItem:
                    if (!el.Check) { AudioScanner.SetDefault(el.Id); devExpanded = false; Rescan(true); }
                    else { devExpanded = false; DoLayout(); }
                    break;
                case El.Slider: drag = el; Capture = true; SetFromX(el, e.X); break;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (drag != null) { SetFromX(drag, e.X); return; }
            var h = HitTest(e.Location);
            if (h != hover)
            {
                hover = h;
                bool hand = h != null && h.Kind != El.Slider && h.Kind != El.Row;
                Cursor = hand ? Cursors.Hand : Cursors.Default;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (drag != null) { drag = null; Capture = false; } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = null; }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            var el = HitTest(PointToClient(Cursor.Position));
            VolTarget t = el != null && (el.Kind == El.Slider || el.Kind == El.Row || el.Kind == El.MuteBtn || el.Kind == El.AppIcon) ? el.T : null;
            if (t != null)
            {
                t.Volume = VolTarget.Clamp(t.Volume + e.Delta / 120f * 0.02f);
                if (t.Mute && e.Delta > 0) t.Mute = false;
            }
            else if (contentH > visH)
                scrollTarget = Math.Max(0, Math.Min(contentH - visH, scrollTarget - e.Delta / 120 * Theme.S(64)));
        }
    }

    // ───────────────────────── Трей ─────────────────────────
    class TrayContext : ApplicationContext
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "TrayMixer";
        readonly NotifyIcon icon;
        readonly MixerForm form = new MixerForm();
        DateTime lastHide = DateTime.MinValue;

        public TrayContext()
        {
            form.Deactivate += delegate { if (form.Visible && !form.IsClosing) { form.CloseAnimated(); lastHide = DateTime.Now; } };
            var h = form.Handle; // создаём окно в UI-потоке

            var menu = new ContextMenuStrip();
            var auto = new ToolStripMenuItem("Запускать вместе с Windows") { Checked = IsAutostart(), CheckOnClick = true };
            auto.Click += delegate { SetAutostart(auto.Checked); };
            menu.Items.Add("Открыть микшер", null, delegate { form.ShowPopup(); });
            menu.Items.Add("Параметры звука Windows", null, delegate { try { Process.Start("ms-settings:apps-volume"); } catch { } });
            menu.Items.Add(auto);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Выход", null, delegate { icon.Visible = false; Application.Exit(); });

            icon = new NotifyIcon { Icon = Icons.TrayIcon(), Text = "Микшер громкости", Visible = true, ContextMenuStrip = menu };
            icon.MouseClick += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                if (form.Visible && !form.IsClosing) { form.CloseAnimated(); return; }
                if ((DateTime.Now - lastHide).TotalMilliseconds < 300) return; // клик по иконке, когда окно было открыто
                form.ShowPopup();
            };
        }

        static bool IsAutostart()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(RunName) != null; } catch { return false; }
        }

        static void SetAutostart(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue(RunName, false);
                }
            }
            catch (Exception ex) { MessageBox.Show("Не удалось изменить автозапуск: " + ex.Message); }
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool created;
            using (var mx = new Mutex(true, "TrayMixer_SingleInstance", out created))
            {
                if (!created) return;
                bool pm = false;
                try { pm = Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }   // per-monitor v2
                if (!pm) { try { Native.SetProcessDPIAware(); } catch { } }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = g.DpiX / 96f;
                Theme.Load();

                string[] args = Environment.GetCommandLineArgs();
                if (args.Length >= 3 && args[1] == "--snapshot")
                {
                    // служебный режим: рисует панель в PNG (для проверки). Доп. флаги: light, dark, devices
                    var f = new MixerForm();
                    for (int i = 3; i < args.Length; i++)
                    {
                        if (args[i] == "light") f.ForceLight = true;
                        if (args[i] == "dark") f.ForceLight = false;
                        if (args[i] == "devices") f.ExpandDevices = true;
                    }
                    var h = f.Handle;
                    f.ShowPopup();
                    for (int i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(30); }
                    using (var bmp = new Bitmap(f.LastFrame.Width, f.LastFrame.Height))
                    {
                        using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.FromArgb(70, 90, 120)); g.DrawImage(f.LastFrame, 0, 0); }
                        bmp.Save(args[2], ImageFormat.Png);
                    }
                    return;
                }
                Application.Run(new TrayContext());
            }
        }
    }
}

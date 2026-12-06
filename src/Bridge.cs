// The 64-bit bridge process (native/src) and the line protocol to it (see native/src/main.cpp).
//
// Vanilla Terraria is 32-bit and the EOS SDK only ships 64-bit Windows binaries, so EOS runs in enderlink-bridge.exe.
// All game traffic goes game <-> 127.0.0.1 TCP <-> bridge <-> EOS P2P; only control messages pass through here.
//
// The bridge's stdout is read from the main thread (Pump, every tick) with a pending ReadLineAsync, so no thread runs
// our code. That matters for tModLoader: when a server asks for other mods, tML reloads every mod - this one too -
// while keeping the connection to the server open, and that connection runs through the bridge. So on such a reload
// the bridge is handed over to the next copy of this mod (Stash / Adopt): only framework objects are kept (Process,
// the stdin writer, the stdout reader and its pending read), which do not tie the old mod assembly in memory.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace EnderLink
{
    internal static class Bridge
    {
        private const string StashKey = "EnderLink.Bridge";

        private static Process _proc;
        private static StreamWriter _in;
        private static StreamReader _out;
        private static Task<string> _read;
        private static readonly object InLock = new object();
        private static readonly Queue<string[]> Inbox = new Queue<string[]>();
        private static IntPtr _job;
        private static string _lastState;  // the last S message, handed over with the process

        public static string Version { get; private set; }  // reported by the bridge itself
        public static bool Exited { get; private set; }

        // The vanilla launcher is Windows only; the tModLoader mod also runs on macOS, with a native macOS bridge.
        internal static readonly bool OnWindows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        internal static string ExeName => OnWindows ? "enderlink-bridge.exe" : "enderlink-bridge";

        public static void Start(string workDir, IDictionary<string, string> cfg)
        {
            if (Adopt()) return;
            var psi = new ProcessStartInfo(Path.Combine(workDir, ExeName))
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
                WorkingDirectory = workDir,
                StandardOutputEncoding = new UTF8Encoding(false),
            };
            _proc = Process.Start(psi);
            KillWithUs(_proc);
            _in = new StreamWriter(_proc.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            _out = _proc.StandardOutput;
            foreach (var kv in cfg) Send("cfg " + kv.Key + "=" + kv.Value);
            Send("start");
        }

        public static void Send(string line)
        {
            lock (InLock)
            {
                if (_in == null || Exited) return;
                try
                {
                    _in.WriteLine(line.Replace('\r', ' ').Replace('\n', ' '));
                }
                catch (Exception)
                {
                    Exited = true;
                }
            }
        }

        // main thread: everything the bridge has written since the last call
        public static bool TryReceive(out string[] message)
        {
            Pump();
            if (Inbox.Count > 0)
            {
                message = Inbox.Dequeue();
                return true;
            }
            message = null;
            return false;
        }

        private static void Pump()
        {
            if (_out == null || Exited) return;
            try
            {
                while (true)
                {
                    if (_read == null) _read = _out.ReadLineAsync();
                    if (!_read.IsCompleted) return;
                    string line = _read.IsFaulted || _read.IsCanceled ? null : _read.Result;
                    _read = null;
                    if (line == null) break;
                    string[] f = Split(line);
                    if (f[0] == "V" && f.Length > 1) Version = f[1];
                    if (f[0] == "S") _lastState = f.Length > 1 ? f[1] : "";
                    Inbox.Enqueue(f);
                }
            }
            catch (Exception)
            {
            }
            Exited = true;
            Inbox.Enqueue(new[] { "X" });
        }

        // fields are \t-separated; \\ \t \n are escaped inside a field
        private static string[] Split(string line)
        {
            var fields = new List<string>();
            var sb = new StringBuilder();
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '\t')
                {
                    fields.Add(sb.ToString());
                    sb.Clear();
                }
                else if (c == '\\' && i + 1 < line.Length)
                {
                    char n = line[++i];
                    sb.Append(n == 'n' ? '\n' : n == 't' ? '\t' : n);
                }
                else
                {
                    sb.Append(c);
                }
            }
            fields.Add(sb.ToString());
            return fields.ToArray();
        }

        // ---- handing the bridge over across a mod reload (tModLoader)
        // Keep the running bridge for the next copy of this mod in this process.
        public static void Stash()
        {
            if (_proc == null || Exited) return;
            AppDomain.CurrentDomain.SetData(StashKey, new object[] { _proc, _in, _out, _read, Version, _lastState, _job });
            _proc = null;
            _in = null;
            _out = null;
            _read = null;
        }

        // Take over a stashed bridge of the same version; an older one is stopped (it deletes its room and exits).
        private static bool Adopt()
        {
            if (!(AppDomain.CurrentDomain.GetData(StashKey) is object[] s) || s.Length < 7) return false;
            AppDomain.CurrentDomain.SetData(StashKey, null);
            var proc = s[0] as Process;
            var stdin = s[1] as StreamWriter;
            string version = s[4] as string;
            bool alive;
            try
            {
                alive = proc != null && !proc.HasExited;
            }
            catch
            {
                alive = false;
            }
            if (!alive || version != Boot.Version)
            {
                try { stdin?.Close(); } catch { }
                return false;
            }
            _proc = proc;
            _in = stdin;
            _out = s[2] as StreamReader;
            _read = s[3] as Task<string>;
            Version = version;
            _lastState = s[5] as string;
            _job = s[6] is IntPtr j ? j : IntPtr.Zero;
            Inbox.Enqueue(new[] { "V", version });
            if (_lastState != null) Inbox.Enqueue(new[] { "S", _lastState });
            Link.Log("took over the running bridge (pid " + proc.Id + ")");
            return true;
        }

        // Stop the bridge: with stdin closed it deletes its room and exits.
        public static void Stop()
        {
            lock (InLock)
            {
                try { _in?.Close(); } catch { }
                _in = null;
                Exited = true;
            }
        }

        // ---- the bridge must not outlive the game, even if the game crashes: a job object that kills it on close.
        // macOS has no job objects; there the bridge exits when its stdin closes, which the OS does when the game dies.
        private static void KillWithUs(Process p)
        {
            if (!OnWindows) return;
            try
            {
                if (_job == IntPtr.Zero)
                {
                    _job = CreateJobObject(IntPtr.Zero, null);
                    var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                    info.BasicLimitInformation.LimitFlags = 0x2000;  // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                    int size = Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
                    IntPtr ptr = Marshal.AllocHGlobal(size);
                    Marshal.StructureToPtr(info, ptr, false);
                    SetInformationJobObject(_job, 9, ptr, (uint)size);  // JobObjectExtendedLimitInformation
                    Marshal.FreeHGlobal(ptr);
                }
                AssignProcessToJobObject(_job, p.Handle);
            }
            catch (Exception)
            {
                // stdin EOF still stops the bridge when the game exits normally
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS
        {
            public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
            public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateJobObject(IntPtr attributes, string name);

        [DllImport("kernel32")]
        private static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint length);

        [DllImport("kernel32")]
        private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    }
}

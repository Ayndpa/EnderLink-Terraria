// EnderLink for Terraria: the launcher.
//
// EnderLink.Terraria.exe runs the player's own, unmodified Terraria.exe inside this process and adds the EnderLink
// panel to it. It can be started three ways:
//   * Steam launch option:  "<path>\EnderLink.Terraria.exe" %command%   (args[0] is then the path of Terraria.exe)
//   * placed next to Terraria.exe and started directly
//   * started from anywhere: Terraria is looked up in the Steam libraries
//
// Terraria runs in its own AppDomain whose base directory is the game folder, started with ExecuteAssemblyByName, so
// for the game nothing changes: the entry assembly is Terraria, Content/ and the native DLLs are found as usual and
// Steam works (steam_appid.txt is in the game folder, which is also our working directory). Before the game starts,
// Boot (loaded into that AppDomain) subscribes to one event; everything else happens from Terraria's own hooks.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace EnderLink
{
    internal static class Program
    {
        // Must match native/src/version.h; the bridge reports its version and a mismatch is shown in the panel.
        public const string Version = "0.2.0";

        [STAThread]
        private static int Main(string[] args)
        {
            string exe = null;
            int skip = 0;
            if (args.Length > 0 && args[0].EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(args[0]))
            {
                exe = Path.GetFullPath(args[0]);  // Steam: "<us>" %command%
                skip = 1;
            }
            exe = exe ?? FindTerraria();
            if (exe == null)
            {
                Fail("Terraria.exe was not found.\n\nPut EnderLink.Terraria.exe into the Terraria folder, or add this to " +
                     "Terraria's Steam launch options:\n\n\"" + Assembly.GetExecutingAssembly().Location + "\" %command%\n\n" +
                     "没有找到 Terraria.exe。请把 EnderLink.Terraria.exe 放进泰拉瑞亚的游戏目录，或者把上面这行填进 Steam 的启动选项。");
                return 1;
            }
            string[] gameArgs = args.Skip(skip).ToArray();
            string gameDir = Path.GetDirectoryName(exe);

            string work;
            try
            {
                work = Extract();
            }
            catch (Exception e)
            {
                Fail("EnderLink could not unpack its files:\n\n" + e.Message);
                return 1;
            }

            Environment.CurrentDirectory = gameDir;  // steam_appid.txt, relative paths the game uses
            SetDllDirectory(gameDir);                // steam_api.dll, ReLogic.Native.dll, ... live next to Terraria.exe
            // Host & Play starts "TerrariaServer.exe" by relative name. For Terraria.exe that resolves through the
            // application's own folder; for us only through the current directory, which Windows skips when this is
            // set (some shells and hardened setups do). It only affects this process and the server it starts.
            Environment.SetEnvironmentVariable("NoDefaultCurrentDirectoryInExePath", null);

            var setup = new AppDomainSetup
            {
                ApplicationBase = gameDir + Path.DirectorySeparatorChar,
                ApplicationName = "Terraria",
            };
            string config = exe + ".config";
            if (File.Exists(config)) setup.ConfigurationFile = config;
            AppDomain domain = AppDomain.CreateDomain("Terraria", null, setup);
            var boot = (Boot)domain.CreateInstanceFromAndUnwrap(Assembly.GetExecutingAssembly().Location, typeof(Boot).FullName);
            boot.Install(work, Version);
            // by name, not by path: the game must be the same Terraria assembly our code is bound to
            int code = domain.ExecuteAssemblyByName(AssemblyName.GetAssemblyName(exe), gameArgs);
            // Terraria.exe would be done here. Returning from Main would still wait for every foreground thread of
            // both AppDomains, so end the process explicitly (the guard kills it if even that blocks).
            try { boot.GameEnded(); } catch { }
            Environment.Exit(code);
            return code;
        }

        // %LOCALAPPDATA%\enderlink\terraria\<version>: the 64-bit bridge, the EOS SDK, bridge.log, the EOS cache
        private static string Extract()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                      "enderlink", "terraria", Version);
            Directory.CreateDirectory(dir);
            var asm = Assembly.GetExecutingAssembly();
            foreach (string name in new[] { "enderlink-bridge.exe", "EOSSDK-Win64-Shipping.dll" })
            {
                byte[] data;
                using (Stream s = asm.GetManifestResourceStream(name))
                {
                    if (s == null) throw new FileNotFoundException("missing resource " + name);
                    data = new byte[s.Length];
                    int off = 0;
                    while (off < data.Length) off += s.Read(data, off, data.Length - off);
                }
                string path = Path.Combine(dir, name);
                if (File.Exists(path) && new FileInfo(path).Length == data.Length && File.ReadAllBytes(path).SequenceEqual(data))
                    continue;
                try
                {
                    File.WriteAllBytes(path, data);
                }
                catch (IOException) when (File.Exists(path))
                {
                    // another Terraria with the same EnderLink build is running and has the file open: it is the same
                    // version (the folder is per version), so the copy on disk is fine
                }
            }
            return dir;
        }

        private static string FindTerraria()
        {
            string here = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "Terraria.exe");
            if (File.Exists(here)) return here;
            foreach (string lib in SteamLibraries())
            {
                string p = Path.Combine(lib, "steamapps", "common", "Terraria", "Terraria.exe");
                if (File.Exists(p)) return p;
            }
            return null;
        }

        private static IEnumerable<string> SteamLibraries()
        {
            var roots = new List<string>();
            foreach (string key in new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam" })
            {
                try
                {
                    if (Registry.GetValue(key, key.StartsWith("HKEY_CURRENT") ? "SteamPath" : "InstallPath", null) is string s && s.Length > 0)
                        roots.Add(s.Replace('/', '\\'));
                }
                catch
                {
                }
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string root in roots)
            {
                if (seen.Add(root)) yield return root;
                string vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
                if (!File.Exists(vdf)) continue;
                string text;
                try
                {
                    text = File.ReadAllText(vdf);
                }
                catch
                {
                    continue;
                }
                foreach (Match m in Regex.Matches(text, "\"path\"\\s*\"([^\"]+)\""))
                {
                    string lib = m.Groups[1].Value.Replace("\\\\", "\\");
                    if (seen.Add(lib)) yield return lib;
                }
            }
        }

        private static void Fail(string text) => MessageBoxW(IntPtr.Zero, text, "EnderLink", 0x10);

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectory(string path);

        [DllImport("user32", CharSet = CharSet.Unicode)]
        private static extern int MessageBoxW(IntPtr hwnd, string text, string caption, uint type);
    }
}

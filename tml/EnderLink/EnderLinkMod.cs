// EnderLink as a tModLoader mod. The game-side code is shared with the vanilla launcher (../../src, compiled with
// TML defined); this file replaces the launcher's Program / Boot / ExitGuard:
//
//   * no launcher: tML loads us, we hook the same two Main events the vanilla build uses (Link.Attach);
//   * the bridge, the EOS SDK and eos.properties ship inside the .tmod (payload/, filled by build.ps1) and are
//     written to <local app data>\enderlink\tmodloader\<version>\ like the vanilla exe does; Windows and macOS each
//     get their own bridge and SDK (%LOCALAPPDATA% / ~/Library/Application Support);
//   * side = Client (build.txt): only the players who use room codes need the mod; servers never ask for it.
//
// tML unloads and reloads every mod when a server asks for other mods, while it stays connected to that server, and
// for EnderLink players that connection runs through the bridge. So on that reload the bridge is handed to the next
// copy of the mod instead of being stopped (see Bridge.Stash).

using System;
using System.IO;
using System.Reflection;
using Terraria;

namespace EnderLink
{
    public sealed class EnderLinkMod : Terraria.ModLoader.Mod
    {
        public override void Load()
        {
            if (Main.dedServ) return;  // e.g. the Host & Play server, if the mod is enabled there too
            try
            {
                Boot.Init(this);
            }
            catch (Exception e)
            {
                // still attach: the panel then says the network helper is not running
                Logger.Error("EnderLink could not unpack its files", e);
            }
            Link.Attach();
        }

        public override void Unload()
        {
            if (Main.dedServ) return;
            Link.Detach(keepBridge: NetReloadActive());
            Boot.Release();
        }

        // ModNet.NetReloadActive: the reload a server asked for (internal to tML). If tML ever renames it, keep the
        // bridge: the next copy takes it over, or stops it if it is a different version.
        private static bool NetReloadActive()
        {
            try
            {
                FieldInfo f = typeof(Main).Assembly.GetType("Terraria.ModLoader.ModNet")
                    ?.GetField("NetReloadActive", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                return f == null || (bool)f.GetValue(null);
            }
            catch
            {
                return true;
            }
        }
    }

    internal static class Boot
    {
        internal static string WorkDir;
        internal static string Version;
        private static EnderLinkMod _mod;

        // rooms are matched on this: tModLoader and vanilla players cannot play together
        internal static string RoomVersion => Version + "-tml";

        internal static void Init(EnderLinkMod mod)
        {
            _mod = mod;
            Version = mod.Version.ToString();
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                      "enderlink", "tmodloader", Version);
            Directory.CreateDirectory(dir);
            foreach (string name in NativeFiles())
            {
                byte[] data = mod.GetFileBytes("payload/" + name) ?? throw new FileNotFoundException("missing payload/" + name);
                string path = Path.Combine(dir, name);
                if (!(File.Exists(path) && new FileInfo(path).Length == data.Length && File.ReadAllBytes(path).AsSpan().SequenceEqual(data)))
                {
                    try
                    {
                        File.WriteAllBytes(path, data);
                    }
                    catch (IOException) when (File.Exists(path))
                    {
                        // in use by a running bridge of the same version (the folder is per version): the file is fine
                    }
                }
                if (name == Bridge.ExeName && !OperatingSystem.IsWindows())
                    File.SetUnixFileMode(path, (UnixFileMode)0b111_101_101);  // rwxr-xr-x
            }
            WorkDir = dir;
        }

        // The bridge and the EOS SDK for this OS. macOS: one universal (arm64 + x86_64) bridge, see native/build-mac.sh.
        private static string[] NativeFiles()
        {
            if (OperatingSystem.IsWindows()) return new[] { "enderlink-bridge.exe", "EOSSDK-Win64-Shipping.dll" };
            if (OperatingSystem.IsMacOS()) return new[] { "enderlink-bridge", "libEOSSDK-Mac-Shipping.dylib" };
            throw new PlatformNotSupportedException("EnderLink supports Windows and macOS, not " + System.Runtime.InteropServices.RuntimeInformation.OSDescription);
        }

        internal static void Release()
        {
            _mod = null;
        }

        internal static Stream OpenResource(string name) => new MemoryStream(_mod.GetFileBytes("payload/" + name));
    }
}

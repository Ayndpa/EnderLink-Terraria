// Runs inside the Terraria AppDomain, before Terraria's own Main.
//
// Terraria ships its libraries (ReLogic, Steamworks.NET, ...) as resources of Terraria.exe and loads them from an
// AssemblyResolve handler that WindowsLaunch.Main installs. Our code needs ReLogic too, so we install the same handler
// first (and cache, so every reference gets the one Assembly instance).
//
// We must not touch Terraria.Main before Program.LaunchGame has set Program.SavePath (Main's static fields read it).
// The first thing Program.RunGame does is LanguageManager.SetLanguage(...), which raises OnLanguageChanged: that is
// where we subscribe to Main's own extension points (OnTickForThirdPartySoftwareOnly, OnPostDraw).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace EnderLink
{
    public sealed class Boot : MarshalByRefObject
    {
        internal static string WorkDir;
        internal static string Version;
        private static readonly Dictionary<string, Assembly> Loaded = new Dictionary<string, Assembly>();
        private static bool _attached;

        // the version rooms are matched on (the tModLoader build adds "-tml", see tml/EnderLink/EnderLinkMod.cs)
        internal static string RoomVersion => Version;

        // eos.properties: embedded into EnderLink.Terraria.exe by build.ps1
        internal static Stream OpenResource(string name) => typeof(Boot).Assembly.GetManifestResourceStream(name);

        public void Install(string workDir, string version)
        {
            WorkDir = workDir;
            Version = version;
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
            Hook();
        }

        public override object InitializeLifetimeService() => null;  // the proxy lives as long as the process

        // called by the launcher after the game's Main has returned
        public void GameEnded() => ExitGuard.Arm("game ended");

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Hook()
        {
            Terraria.Localization.LanguageManager.Instance.OnLanguageChanged += OnLanguageChanged;
        }

        private static void OnLanguageChanged(Terraria.Localization.LanguageManager manager)
        {
            if (_attached)
            {
                Link.OnLanguageChanged();
                return;
            }
            _attached = true;
            try
            {
                Link.Attach();
            }
            catch (Exception e)
            {
                Link.LogStatic("attach failed: " + e);
            }
        }

        private static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            string name = new AssemblyName(args.Name).Name;
            if (name == "Terraria" || name.StartsWith("EnderLink")) return null;
            lock (Loaded)
            {
                if (Loaded.TryGetValue(name, out Assembly done)) return done;
                Assembly terraria = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "Terraria");
                if (terraria == null) return null;
                string resource = terraria.GetManifestResourceNames().FirstOrDefault(r => r.EndsWith(name + ".dll"));
                if (resource == null) return null;
                using (Stream s = terraria.GetManifestResourceStream(resource))
                {
                    var data = new byte[s.Length];
                    int off = 0;
                    while (off < data.Length) off += s.Read(data, off, data.Length - off);
                    Assembly a = Assembly.Load(data);
                    Loaded[name] = a;
                    return a;
                }
            }
        }
    }
}

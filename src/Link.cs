// Glue between Terraria and the bridge. Everything here runs on Terraria's main thread, from the game's own
// extension points: Main.OnTickForThirdPartySoftwareOnly (every update, menu and in game) and Main.OnPostDraw.
// Shared by the vanilla launcher and the tModLoader mod (TML: tML is based on Terraria 1.4.4, see the #if blocks).
//
//   host : while the player is in a Host & Play world (Netplay.IsHostAndPlay), "host <port> <world>" once a second;
//          the bridge opens / keeps the EOS room. Host & Play's TerrariaServer.exe listens on 127.0.0.1:7777.
//   join : the panel sends "join <code> <password>"; when the bridge has found the room it answers J <port>; we open
//          the character list and, once a character is picked, connect to 127.0.0.1:<port> like to any IP server.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameContent.UI.States;
using Terraria.UI;

namespace EnderLink
{
    internal static class Link
    {
        public static BridgeState State = new BridgeState();
        public static int StateVersion;  // bumped whenever State changes (the panel rebuilds)

        private static bool _started, _bridgeDead;
        private static Panel _panel;
        private static int _menuModeBefore;
        private static UIState _menuStateBefore;
        private static bool _f3Down;
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static double _nextHostReport;
        private static bool _reportedHosting;
        private static string _sentName;
        private static int _pendingPort;
        private static string _pendingTitle;
        private static double _pendingSince;
        private static bool _pendingWarned;
        private static StreamWriter _log;

        public static void Attach()
        {
            Main.OnTickForThirdPartySoftwareOnly += Tick;
            Main.OnPostDraw += Draw;
        }

#if TML
        // the mod is being unloaded: nothing of ours may stay hooked into the game (tML unloads the mod's assembly)
        public static void Detach(bool keepBridge)
        {
            Main.OnTickForThirdPartySoftwareOnly -= Tick;
            Main.OnPostDraw -= Draw;
            try
            {
                if (PanelOpen && Main.gameMenu)
                {
                    Main.MenuUI.SetState(null);
                    Main.menuMode = 0;
                }
                RestoreIme();
            }
            catch (Exception e)
            {
                Log("detach: " + e.Message);
            }
            if (keepBridge) Bridge.Stash();
            else Bridge.Stop();
            Log(keepBridge ? "unloaded, bridge kept for the reload" : "unloaded, bridge stopped");
            lock (LogLock)
            {
                _log?.Dispose();
                _log = null;
            }
        }
#endif

        public static void OnLanguageChanged() => StateVersion++;

        private static double Now => Clock.Elapsed.TotalSeconds;

        // ------------------------------------------------------------------------------------------ update
        private static void Tick()
        {
            try
            {
                if (Main.dedServ) return;
#if !TML
                ExitGuard.Tick();
#endif
                if (!_started) Start();
                Receive();
                Hotkey();
                ImeGuard();
                ReportHosting();
                ReportIdentity();
                PendingJoin();
            }
            catch (Exception e)
            {
                Log("tick: " + e);
            }
        }

        private static void Start()
        {
            _started = true;
            try
            {
                Bridge.Start(Boot.WorkDir, ReadConfig());
            }
            catch (Exception e)
            {
                Log("bridge start failed: " + e);
                _bridgeDead = true;
            }
        }

        private static Dictionary<string, string> ReadConfig()
        {
            var cfg = new Dictionary<string, string>();
            using (Stream s = Boot.OpenResource("eos.properties"))
            using (var r = new StreamReader(s))
            {
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0 && !line.StartsWith("#")) cfg[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            }
            cfg["workdir"] = Boot.WorkDir;
#if TML
            cfg["flavor"] = "tml";  // rooms of tML and vanilla players are told apart (they cannot play together)
#endif
            cfg["name"] = Main.player[Main.myPlayer]?.name is string n && n.Length > 0 ? n : Environment.UserName;
            // optional overrides, as in the Minecraft build: ENDERLINK_ROOM_CODE, ENDERLINK_JOIN, ENDERLINK_HOST_PORT, ...
            foreach (System.Collections.DictionaryEntry e in Environment.GetEnvironmentVariables())
            {
                string k = (string)e.Key;
                if (k.StartsWith("ENDERLINK_", StringComparison.OrdinalIgnoreCase))
                    cfg[k.Substring(10).ToLowerInvariant()] = (string)e.Value;
            }
            return cfg;
        }

        private static void Receive()
        {
            while (Bridge.TryReceive(out string[] m))
            {
                switch (m[0])
                {
                    case "L":
                        break;  // the bridge writes its own log (bridge.log)
                    case "S":
                        State = BridgeState.Parse(m.Length > 1 ? m[1] : "");
                        StateVersion++;
                        break;
                    case "E":
                        if (m.Length >= 4) Toasts.Add(m[1], Lang.Msg(m[2]), Lang.Msg(m[3]));
                        break;
                    case "J":
                        if (m.Length >= 3 && int.TryParse(m[1], out int port))
                        {
                            _pendingPort = port;
                            _pendingTitle = m[2];
                            _pendingSince = Now;
                            _pendingWarned = false;
                        }
                        break;
                    case "X":
                        _bridgeDead = true;
                        StateVersion++;
                        Toasts.Add("error", Lang.T("toast.bridge.dead"), Lang.T("toast.bridge.dead.body"));
                        break;
                }
            }
        }

        public static bool BridgeDead => _bridgeDead;

        private static void Hotkey()
        {
            KeyboardState ks = Keyboard.GetState();
            bool down = ks.IsKeyDown(Keys.F3) && (ks.IsKeyDown(Keys.LeftShift) || ks.IsKeyDown(Keys.RightShift));
            if (down && !_f3Down && Main.instance.IsActive) TogglePanel();
            _f3Down = down;
        }

        private static void ReportHosting()
        {
            bool hosting = !Main.gameMenu && Main.netMode == 1 && IsHostAndPlay() && Netplay.Connection.IsActive;
            if (hosting)
            {
                if (Now >= _nextHostReport)
                {
                    Bridge.Send("host " + Netplay.ListenPort + " " + Main.worldName);
                    _nextHostReport = Now + 1.0;
                }
                _reportedHosting = true;
            }
            else if (_reportedHosting)
            {
                Bridge.Send("unhost");
                _reportedHosting = false;
                _nextHostReport = 0;
            }
        }

        // Host & Play: we are a client of our own server. 1.4.4 (tML) has no Netplay.IsHostAndPlay, and Main.tServer is
        // let go of (set to null) as soon as the player spawns (Player.Spawn -> ReleaseHostAndPlayProcess). What stays
        // is Main.menuServer: only the menu's Host (and AutoHost) set it, and Join clears it (so does our Connect).
        private static bool IsHostAndPlay()
        {
#if TML
            return Main.menuServer;
#else
            return Netplay.IsHostAndPlay;
#endif
        }

        // the selected character's name is what the host's player list shows
        private static void ReportIdentity()
        {
            string n = Main.player[Main.myPlayer]?.name;
            if (string.IsNullOrEmpty(n) || n == _sentName) return;
            _sentName = n;
            Bridge.Send("identity " + n);
        }

        // ------------------------------------------------------------------------------------------ join
        private static void PendingJoin()
        {
            if (_pendingPort == 0) return;
            if (Now - _pendingSince > 120)
            {
                _pendingPort = 0;
                return;
            }
            if (!Main.gameMenu)
            {
                if (!_pendingWarned)
                {
                    _pendingWarned = true;
                    Toasts.Add("found", Lang.T("toast.join.ingame", _pendingTitle), Lang.T("toast.join.ingame.body"));
                }
                return;
            }
            if (Main.menuMode == 10 || Main.menuMode == 14) return;  // still leaving the old world / connecting
            int port = _pendingPort;
            _pendingPort = 0;
            BeginJoin(port);
        }

        // Same flow as Multiplayer → Join: pick a character, then connect. Main.SelectPlayer runs our callback.
        private static void BeginJoin(int port)
        {
            ClosePanel(silent: true);
            Main.LoadPlayers();
            Main.menuMultiplayer = true;
            Main.menuServer = false;
            Main.ClearPendingPlayerSelectCallbacks();
#if TML
            // not public in 1.4.4, and a Main.OnPlayerSelected(PlayerFileData) there
            System.Reflection.FieldInfo f = typeof(Main).GetField("_pendingCharacterSelect",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            f.SetValue(null, Delegate.CreateDelegate(f.FieldType, new PendingConnect { Port = port }, nameof(PendingConnect.Selected)));
#else
            Main._pendingCharacterSelect = () => Connect(port);
#endif
            Main.menuMode = 1;

            // test only: pick the character (ENDERLINK_DEBUG_AUTO_PLAYER = its name, or 1 for the first one), so a
            // second instance can be driven without clicking (see docs/DEVELOPMENT.md, testing on one computer)
            string auto = Environment.GetEnvironmentVariable("ENDERLINK_DEBUG_AUTO_PLAYER");
            if (!string.IsNullOrEmpty(auto))
            {
                Terraria.IO.PlayerFileData p = Main.PlayerList.Find(x => auto == "1" || x.Name == auto);
                Log("debug auto player: " + (p?.Name ?? "none of " + Main.PlayerList.Count));
                if (p != null) Main.SelectPlayer(p);
            }
        }

#if TML
        private sealed class PendingConnect
        {
            public int Port;

            // 1.4.4's SelectPlayer hands the pick to this callback and returns before making it the active player
            // (1.4.6 activates it first), so do what SelectPlayer would have done for a multiplayer pick
            public void Selected(Terraria.IO.PlayerFileData player)
            {
                Main.ServerSideCharacter = false;
                player.SetAsActive();
                Connect(Port);
            }
        }
#endif

        private static void Connect(int port)
        {
            ReportIdentity();  // the character just picked: the bridge names us with it in the tunnel handshake
#if !TML
            Main.ServerHasRemoteIP = false;
            Main.ServerHasPassword = false;
            Main.LocalModeServer = true;  // not a server to remember: the port changes every time
#endif
            Main.autoPass = false;
            Netplay.ServerPassword = "";
            Netplay.SetRemoteIP("127.0.0.1");
            Netplay.ListenPort = port;
            Main.StartClientGameplay();
        }

        // ------------------------------------------------------------------------------------------ panel
        public static bool PanelOpen =>
            Main.gameMenu ? Main.menuMode == 888 && IsOurs(Main.MenuUI.CurrentState)
                          : Main.inFancyUI && IsOurs(Main.InGameUI.CurrentState);

        private static bool IsOurs(UIState s) => s != null && (s == _panel || s is UIVirtualKeyboard && _panel != null && _panel.Prompting);

        public static void TogglePanel()
        {
            if (PanelOpen) ClosePanel();
            else OpenPanel();
        }

        private static void OpenPanel()
        {
            if (_panel == null) _panel = new Panel();
            _panel.Prompting = false;
            if (Main.gameMenu)
            {
                if (Main.menuMode == 10 || Main.menuMode == 14) return;  // loading / connecting
                _menuModeBefore = Main.menuMode;
                _menuStateBefore = Main.menuMode == 888 ? Main.MenuUI.CurrentState : null;
                Main.menuMode = 888;
                Main.MenuUI.SetState(_panel);
            }
            else
            {
                IngameFancyUI.OpenUIState(_panel);
            }
            Sound(10);
        }

        public static void ClosePanel(bool silent = false)
        {
            if (!PanelOpen) return;
            if (_panel != null) _panel.Prompting = false;
            if (Main.gameMenu)
            {
                if (_menuModeBefore == 888 && _menuStateBefore != null && _menuStateBefore != _panel)
                {
                    Main.MenuUI.SetState(_menuStateBefore);
                    Main.menuMode = 888;
                }
                else
                {
                    Main.MenuUI.SetState(null);
                    Main.menuMode = _menuModeBefore == 888 ? 0 : _menuModeBefore;
                }
                if (!silent) Sound(11);
            }
            else
            {
#if TML
                IngameFancyUI.Close();
#else
                IngameFancyUI.Close(silent);
#endif
            }
        }

        // Terraria's own text entry screen (the one used for IP / port / password), then back to the panel
        public static void Prompt(string label, string start, int maxLength, bool hide, Action<string> done)
        {
            _panel.Prompting = true;
            // 1.4.4 (tML) has no length limit here; the callers clip what comes back
            var kb = new UIVirtualKeyboard(label, start ?? "", text =>
            {
                done(text ?? "");
                ShowPanelState();
#if TML
            }, ShowPanelState, 0, true) { HideContents = hide };
#else
            }, ShowPanelState, 0, allowEmpty: true, maxLength) { HideContents = hide };
#endif
            if (Main.gameMenu)
            {
                Main.menuMode = 888;
                Main.MenuUI.SetState(kb);
            }
            else
            {
                Main.inFancyUI = true;
                Main.InGameUI.SetState(kb);
            }
        }

        private static void ShowPanelState()
        {
            _panel.Prompting = false;
            Main.clrInput();
            if (Main.gameMenu)
            {
                Main.menuMode = 888;
                Main.MenuUI.SetState(_panel);
            }
            else
            {
                Main.inFancyUI = true;
                Main.InGameUI.SetState(_panel);
            }
        }

        // Room codes and passwords are A-Z / 0-9, but a Chinese / Japanese / Korean IME would turn the letters into
        // a composition. While one of our prompts is open, detach the window's input context (keys then arrive as
        // plain characters through Terraria's own text input); put it back afterwards. Terraria re-attaches it when
        // the window regains focus, so this is checked every tick.
        private static IntPtr _savedImc, _imeHwnd;
        private static bool _imeOff;

        private static void ImeGuard()
        {
            if (!Bridge.OnWindows) return;  // imm32 / user32 (the tModLoader mod also runs on macOS)
            bool want = _panel != null && _panel.Prompting && PanelOpen && Main.instance.IsActive;
            if (want)
            {
#if TML
                // FNA's Window.Handle is an SDL window, not a Win32 one; the active window of this (the main) thread is
                IntPtr hwnd = GetActiveWindow();
                if (hwnd == IntPtr.Zero) return;
#else
                IntPtr hwnd = Main.instance.Window.Handle;
#endif
                if (_imeOff && hwnd != _imeHwnd) RestoreIme();
                _imeHwnd = hwnd;
                IntPtr ctx = ImmGetContext(hwnd);
                if (ctx != IntPtr.Zero)
                {
                    ImmReleaseContext(hwnd, ctx);
                    IntPtr prev = ImmAssociateContext(hwnd, IntPtr.Zero);
                    if (prev != IntPtr.Zero) _savedImc = prev;
                }
                _imeOff = true;
            }
            else
            {
                RestoreIme();
            }
        }

        private static void RestoreIme()
        {
            if (!_imeOff || !Bridge.OnWindows) return;
            IntPtr hwnd = _imeHwnd;
            IntPtr cur = ImmGetContext(hwnd);
            if (cur != IntPtr.Zero) ImmReleaseContext(hwnd, cur);
            else if (_savedImc != IntPtr.Zero) ImmAssociateContext(hwnd, _savedImc);
            _savedImc = IntPtr.Zero;
            _imeOff = false;
        }

        [System.Runtime.InteropServices.DllImport("user32")]
        private static extern IntPtr GetActiveWindow();

        [System.Runtime.InteropServices.DllImport("imm32")]
        private static extern IntPtr ImmGetContext(IntPtr hwnd);

        [System.Runtime.InteropServices.DllImport("imm32")]
        private static extern bool ImmReleaseContext(IntPtr hwnd, IntPtr ctx);

        [System.Runtime.InteropServices.DllImport("imm32")]
        private static extern IntPtr ImmAssociateContext(IntPtr hwnd, IntPtr ctx);

        // ------------------------------------------------------------------------------------------ draw
        private static void Draw(GameTime time)
        {
            try
            {
                // nothing to draw with until the splash screen has loaded the game's fonts
                if (Main.dedServ || Main.showSplash || Terraria.GameContent.FontAssets.MouseText?.IsLoaded != true) return;
                SpriteBatch sb = Main.spriteBatch;
                sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None,
                         RasterizerState.CullCounterClockwise, null, Main.UIScaleMatrix);
                try
                {
                    if (Main.gameMenu && Main.menuMode == 0)
                        Utils.DrawBorderString(sb, Lang.T("footer", Boot.Version), new Vector2(10f, 8f), Color.White * 0.8f, 0.8f);
                    Toasts.Draw(sb);
                }
                finally
                {
                    sb.End();
                }
            }
            catch (Exception e)
            {
                Log("draw: " + e);
            }
        }

        // the menu sounds by their legacy ids (10 open, 11 close, 12 tick); tML only has them as SoundStyles
        public static void Sound(int id)
        {
#if TML
            Terraria.Audio.SoundEngine.PlaySound(id == 10 ? Terraria.ID.SoundID.MenuOpen
                                                 : id == 11 ? Terraria.ID.SoundID.MenuClose : Terraria.ID.SoundID.MenuTick);
#else
            Terraria.Audio.SoundEngine.PlaySound(id);
#endif
        }

        // ------------------------------------------------------------------------------------------ log
        private static string _lastLog;

        private static readonly object LogLock = new object();

        public static void Log(string s)
        {
            lock (LogLock)  // also called from the exit guard's threads
            {
                if (s == _lastLog) return;  // a failing per-frame hook must not fill the disk
                _lastLog = s;
                try
                {
                    if (_log == null && Boot.WorkDir != null)
                        _log = new StreamWriter(Path.Combine(Boot.WorkDir, "game.log"), true) { AutoFlush = true };
                    _log?.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " " + s);
                }
                catch
                {
                }
            }
        }

        public static void LogStatic(string s) => Log(s);
    }
}

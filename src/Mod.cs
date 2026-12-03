// Glue between Terraria and the bridge. Everything here runs on Terraria's main thread, from the game's own
// extension points: Main.OnTickForThirdPartySoftwareOnly (every update, menu and in game) and Main.OnPostDraw.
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
    internal static class Mod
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

        public static void OnLanguageChanged() => StateVersion++;

        private static double Now => Clock.Elapsed.TotalSeconds;

        // ------------------------------------------------------------------------------------------ update
        private static void Tick()
        {
            try
            {
                if (Main.dedServ) return;
                ExitGuard.Tick();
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
            var cfg = new Dictionary<string, string>();
            using (Stream s = typeof(Mod).Assembly.GetManifestResourceStream("eos.properties"))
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
            cfg["name"] = Main.player[Main.myPlayer]?.name is string n && n.Length > 0 ? n : Environment.UserName;
            // optional overrides, as in the Minecraft build: ENDERLINK_ROOM_CODE, ENDERLINK_JOIN, ENDERLINK_HOST_PORT, ...
            foreach (System.Collections.DictionaryEntry e in Environment.GetEnvironmentVariables())
            {
                string k = (string)e.Key;
                if (k.StartsWith("ENDERLINK_", StringComparison.OrdinalIgnoreCase))
                    cfg[k.Substring(10).ToLowerInvariant()] = (string)e.Value;
            }
            try
            {
                Bridge.Start(Boot.WorkDir, cfg);
            }
            catch (Exception e)
            {
                Log("bridge start failed: " + e);
                _bridgeDead = true;
            }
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
            bool hosting = !Main.gameMenu && Main.netMode == 1 && Netplay.IsHostAndPlay && Netplay.Connection.IsActive;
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
            Main._pendingCharacterSelect = () => Connect(port);
            Main.menuMode = 1;
        }

        private static void Connect(int port)
        {
            ReportIdentity();  // the character just picked: the bridge names us with it in the tunnel handshake
            Main.ServerHasRemoteIP = false;
            Main.ServerHasPassword = false;
            Main.LocalModeServer = true;  // not a server to remember: the port changes every time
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
            Terraria.Audio.SoundEngine.PlaySound(10);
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
                if (!silent) Terraria.Audio.SoundEngine.PlaySound(11);
            }
            else
            {
                IngameFancyUI.Close(silent);
            }
        }

        // Terraria's own text entry screen (the one used for IP / port / password), then back to the panel
        public static void Prompt(string label, string start, int maxLength, bool hide, Action<string> done)
        {
            _panel.Prompting = true;
            var kb = new UIVirtualKeyboard(label, start ?? "", text =>
            {
                done(text ?? "");
                ShowPanelState();
            }, ShowPanelState, 0, allowEmpty: true, maxLength) { HideContents = hide };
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
        private static IntPtr _savedImc;
        private static bool _imeOff;

        private static void ImeGuard()
        {
            bool want = _panel != null && _panel.Prompting && PanelOpen && Main.instance.IsActive;
            IntPtr hwnd = Main.instance.Window.Handle;
            if (want)
            {
                IntPtr ctx = ImmGetContext(hwnd);
                if (ctx != IntPtr.Zero)
                {
                    ImmReleaseContext(hwnd, ctx);
                    IntPtr prev = ImmAssociateContext(hwnd, IntPtr.Zero);
                    if (prev != IntPtr.Zero) _savedImc = prev;
                }
                _imeOff = true;
            }
            else if (_imeOff)
            {
                IntPtr cur = ImmGetContext(hwnd);
                if (cur != IntPtr.Zero) ImmReleaseContext(hwnd, cur);
                else if (_savedImc != IntPtr.Zero) ImmAssociateContext(hwnd, _savedImc);
                _savedImc = IntPtr.Zero;
                _imeOff = false;
            }
        }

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

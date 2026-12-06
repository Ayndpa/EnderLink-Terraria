// The EnderLink panel (Shift+F3), built from Terraria's own UI: a UIState with the same layout and colours as the
// game's multiplayer screens (title tab, dark-blue UIPanel with a UIList, big Back / action buttons at the bottom),
// the character-creation "plates" for values, UITextPanel buttons and Terraria's own text entry (UIVirtualKeyboard).
// In the main menu it is a MenuUI page (menuMode 888); in game it opens like the achievements / emotes screens
// (IngameFancyUI).

using System;
using System.Text.RegularExpressions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using ReLogic.OS;
using Terraria;
using Terraria.GameContent.UI.Elements;
using Terraria.ID;
using Terraria.UI;
using Terraria.UI.Gamepad;

namespace EnderLink
{
    internal sealed class Panel : UIState, IHaveBackButtonCommand
    {
        private static readonly Color PanelBack = new Color(33, 43, 79) * 0.8f;
        private static readonly Color ButtonBack = new Color(63, 82, 151) * 0.7f;
        private static readonly Color ButtonHover = new Color(73, 94, 171);
        private static readonly Color Muted = new Color(170, 170, 190);
        private static readonly Color Good = new Color(120, 230, 120);
        private static readonly Color Bad = new Color(255, 120, 110);

        public bool Prompting;  // our UIVirtualKeyboard is showing

        private UIElement _outer;
        private UIList _list;
        private UIScrollbar _bar;
        private UITextPanel<string> _back, _action;
        private int _builtVersion = -1;
        private bool _builtHosting, _builtInGame;
        private string _code = "", _password = "";

        public override void OnInitialize()
        {
            _outer = new UIElement { HAlign = 0.5f };
            _outer.Width.Set(0f, 0.8f);
            _outer.MaxWidth.Set(640f, 0f);
            _outer.Top.Set(200f, 0f);
            _outer.Height.Set(-240f, 1f);
            Append(_outer);

            var box = new UIPanel { BackgroundColor = PanelBack };
            box.Width.Set(0f, 1f);
            box.Height.Set(-110f, 1f);
            box.SetPadding(10f);
            _outer.Append(box);

            _list = new UIList { ListPadding = 6f };
            _list.Width.Set(-25f, 1f);
            _list.Height.Set(0f, 1f);
            box.Append(_list);
            _bar = new UIScrollbar { HAlign = 1f };
            _bar.Height.Set(0f, 1f);
            _bar.SetView(100f, 1000f);
            box.Append(_bar);
            _list.SetScrollbar(_bar);

            var title = new UITextPanel<string>("EnderLink", 0.8f, large: true) { HAlign = 0.5f, BackgroundColor = new Color(73, 94, 171) };
            title.Top.Set(-40f, 0f);
            title.SetPadding(15f);
            _outer.Append(title);

            _back = BigButton(Lang.T("ui.back"), () => Link.ClosePanel());
            _back.HAlign = 0f;
            _outer.Append(_back);
            _action = BigButton("", OnAction);
            _action.HAlign = 1f;
            _outer.Append(_action);
        }

        public override void OnActivate()
        {
            _builtVersion = -1;
            base.OnActivate();
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (_builtVersion != Link.StateVersion || _builtHosting != Link.State.Hosting || _builtInGame != !Main.gameMenu)
                Rebuild();
        }

        // Esc / the gamepad's back button in menus: Terraria runs the command the current screen set this frame
        // (7 = IHaveBackButtonCommand.HandleBackButtonUsage). In game, Esc closes fancy UIs by itself.
        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            if (Main.gameMenu) UILinkPointNavigator.Shortcuts.BackButtonCommand = 7;
            base.DrawSelf(spriteBatch);
        }

        public void HandleBackButtonUsage() => Link.ClosePanel();

#if TML
        public UIState PreviousUIState { get; set; }  // 1.4.4 has it on the interface; Link.ClosePanel restores the page
#endif

        // ------------------------------------------------------------------------------------------ content
        private void Rebuild()
        {
            BridgeState st = Link.State;
            _builtVersion = Link.StateVersion;
            _builtHosting = st.Hosting;
            _builtInGame = !Main.gameMenu;
            float scroll = _bar.ViewPosition;
            _list.Clear();

            _list.Add(Line(StatusText(st), StatusColor(st)));
            if (st.Hosting) BuildHost(st);
            else BuildJoin(st);

            _list.Add(Line(Lang.T("footer", Boot.Version), Muted, 0.75f));
            _back.SetText(Lang.T("ui.back"));
            _action.SetText(st.Hosting ? Lang.T("room.invite") : Lang.T("join.button"));
            Recalculate();
            _bar.ViewPosition = scroll;
        }

        private void BuildHost(BridgeState st)
        {
            _list.Add(Line(Lang.T("room.code") + " · " + st.Motd, Muted));
            var code = new UIText(st.Code, 0.9f, large: true) { HAlign = 0.5f, TextColor = new Color(255, 231, 69) };
            _list.Add(Wrap(code, 52f));
            _list.Add(Row(46f,
                SmallButton(Lang.T("room.invite"), CopyInvite),
                SmallButton(Lang.T("room.copy"), CopyCode),
                SmallButton(Lang.T("manage.newcode"), () => Bridge.Send("newcode"))));

            _list.Add(new Plate(Lang.T("room.pw"), st.Password, Lang.T("room.pw.hint"), () =>
                Link.Prompt(Lang.T("room.pw.prompt"), st.Password, 16, false, SetPassword)));
            _list.Add(Line(Lang.T("room.pw.rules"), Muted, 0.8f));
            _list.Add(Row(46f, SmallButton(Lang.T("manage.lock", Lang.T(st.Locked ? "option.on" : "option.off")),
                                           () => Bridge.Send(st.Locked ? "lock 0" : "lock 1"))));

            _list.Add(Line(Lang.T("manage.players", st.Players.Count), Color.White, 1f));
            if (st.Players.Count == 0) _list.Add(Line(Lang.T("manage.players.none"), Muted, 0.85f));
            foreach (BridgeState.Peer p in st.Players)
            {
                string route = string.IsNullOrEmpty(p.Route) ? "" : "  ·  " + Lang.T("route." + p.Route);
                string puid = p.Puid;
                _list.Add(PersonRow(p.Name + route,
                    SmallButton(Lang.T("manage.kick"), () => Bridge.Send("kick " + puid)),
                    SmallButton(Lang.T("manage.ban"), () => Bridge.Send("ban " + puid))));
            }
            if (st.BannedPlayers.Count > 0)
            {
                _list.Add(Line(Lang.T("manage.banned", st.BannedPlayers.Count), Color.White, 1f));
                foreach (BridgeState.Banned b in st.BannedPlayers)
                {
                    string puid = b.Puid;
                    _list.Add(PersonRow(b.Name, SmallButton(Lang.T("manage.unban"), () => Bridge.Send("unban " + puid))));
                }
            }
        }

        private void BuildJoin(BridgeState st)
        {
            _list.Add(Para(Lang.T("join.help")));
            _list.Add(new Plate(Lang.T("join.code"), Pretty(_code), Lang.T("join.code.hint"), () =>
                Link.Prompt(Lang.T("join.code.prompt"), Pretty(_code), 9, false, s => _code = Clip(Alnum(s), 8))));
            _list.Add(new Plate(Lang.T("join.pass"), _password, Lang.T("join.pass.hint"), () =>
                Link.Prompt(Lang.T("join.pass.prompt"), _password, 16, false, s => _password = Clip(Alnum(s), 16))));
            _list.Add(Row(46f, SmallButton(Lang.T("join.paste"), PasteInvite)));

            BridgeState.Joining j = st.Join;
            if (j != null)
            {
                string text;
                Color color = Color.White;
                if (j.Status == "searching") text = Lang.T("join.searching", j.Code);
                else if (j.Status == "version")
                {
                    Lang.VersionPair(j.HostVersion, Boot.RoomVersion, out string host, out string mine);
                    text = Lang.T("join.version", host, mine);
                    color = Bad;
                }
                else if (j.NeedPassword && _password.Length == 0)
                {
                    text = Lang.T("join.needpw", j.Host);
                    color = Bad;
                }
                else
                {
                    text = Lang.T("join.found", j.Host);
                    color = Good;
                }
                _list.Add(Line(text, color));
            }
            _list.Add(Para(Main.gameMenu || Main.netMode == 0 ? Lang.T("host.help") : Lang.T("host.client")));
        }

        // ------------------------------------------------------------------------------------------ actions
        private void OnAction()
        {
            if (Link.State.Hosting) CopyInvite();
            else Join();
        }

        private void Join()
        {
            if (_code.Length != 8)
            {
                Toasts.Add("error", Lang.T("toast.code.short"), Lang.T("toast.code.short.body"));
                return;
            }
            Bridge.Send("join " + _code + (_password.Length > 0 ? " " + _password : ""));
            bool online = Link.State.Status == "online";
            Toasts.Add("info", Lang.T("toast.joining", Pretty(_code)), Lang.T(online ? "toast.joining.online" : "toast.joining.offline"));
            Link.StateVersion++;
        }

        private static void SetPassword(string s)
        {
            string pw = Clip(Alnum(s), 16);
            if (pw.Length > 0 && pw.Length < 4)
            {
                Toasts.Add("error", Lang.T("toast.pw.short"), Lang.T("toast.pw.short.body"));
                return;
            }
            Bridge.Send("pw " + pw);
        }

        private static string InviteText()
        {
            BridgeState st = Link.State;
            return Lang.T("invite.code", st.Code) + (st.Password.Length > 0 ? Lang.T("invite.password", st.Password) : "");
        }

        private static void CopyInvite()
        {
            string s = InviteText();
            SetClipboard(s);
            Toasts.Add("info", Lang.T("toast.copied.invite"), s);
        }

        private static void CopyCode()
        {
            SetClipboard(Link.State.Code);
            Toasts.Add("info", Lang.T("toast.copied.code", Link.State.Code), Lang.T("toast.copied.code.body"));
        }

        private static readonly Regex InvitePw = new Regex(
            @"(?i)(?<![A-Za-z0-9])(?:密码|密碼|password|passwort|mot de passe|contraseña|пароль|パスワード|pw)[:：\s]*([A-Za-z0-9]{1,16})");

        private void PasteInvite()
        {
            string clip = GetClipboard();
            Match code = Regex.Match(clip ?? "", @"([A-Za-z0-9]{4})-([A-Za-z0-9]{4})");
            if (!code.Success)
            {
                string raw = Alnum(clip ?? "");
                if (raw.Length != 8)
                {
                    Toasts.Add("error", Lang.T("toast.paste.none"), "");
                    return;
                }
                _code = raw;
            }
            else
            {
                _code = Alnum(code.Groups[1].Value + code.Groups[2].Value);
            }
            Match pw = InvitePw.Match(clip ?? "");
            _password = pw.Success ? Alnum(pw.Groups[1].Value) : "";
            _builtVersion = -1;
        }

        private static void SetClipboard(string s)
        {
            try
            {
                Platform.Get<IClipboard>().Value = s;
            }
            catch (Exception e)
            {
                Link.Log("clipboard: " + e.Message);
            }
        }

        private static string GetClipboard()
        {
            try
            {
                return Platform.Get<IClipboard>().Value;
            }
            catch
            {
                return "";
            }
        }

        // ------------------------------------------------------------------------------------------ helpers
        private static string StatusText(BridgeState st)
        {
            if (Link.BridgeDead) return Lang.T("status.bridge");
            if (Bridge.Version != null && Bridge.Version != Boot.Version) return Lang.T("status.bridge.version", Bridge.Version, Boot.Version);
            if (st.Status == "online")
            {
                string s = Lang.T("status.online") + "  ·  " + Lang.T("status.nat", Lang.T("nat." + st.Nat));
                return st.Hosting ? s + "  ·  " + Lang.T("room.online", st.Players.Count) : s;
            }
            if (st.Status == "error") return Lang.T("status.error", st.Error);
            return st.Waited > 3 ? Lang.T("status.connecting.secs", st.Waited) : Lang.T("status.connecting");
        }

        private static Color StatusColor(BridgeState st) =>
            Link.BridgeDead || st.Status == "error" ? Bad : st.Status == "online" ? Good : Color.White;

        private static string Alnum(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in s ?? "")
                if (c < 128 && char.IsLetterOrDigit(c)) sb.Append(char.ToUpperInvariant(c));
            return sb.ToString();
        }

        private static string Clip(string s, int max) => s.Length > max ? s.Substring(0, max) : s;

        private static string Pretty(string code) => code.Length == 8 ? code.Substring(0, 4) + "-" + code.Substring(4) : code;

        private static UIElement Line(string text, Color color, float scale = 0.9f)
        {
            var t = new UIText(text, scale) { TextColor = color, VAlign = 0.5f };
            return Wrap(t, 28f * scale + 4f);
        }

        private static UIElement Para(string text)
        {
            var t = new UIText(text, 0.85f) { TextColor = Muted, IsWrapped = true };
            t.Width.Set(0f, 1f);
            var e = new UIElement();
            e.Width.Set(0f, 1f);
            e.Height.Set(0f, 0f);
            e.Append(t);
            e.OnUpdate += _ =>
            {
                // the wrapped text knows its height only after layout
                float h = t.MinHeight.Pixels;
                if (Math.Abs(e.Height.Pixels - h) > 0.5f)
                {
                    e.Height.Set(h, 0f);
                    e.Parent?.Parent?.Recalculate();
                }
            };
            return e;
        }

        private static UIElement Wrap(UIElement inner, float height)
        {
            var e = new UIElement();
            e.Width.Set(0f, 1f);
            e.Height.Set(height, 0f);
            e.Append(inner);
            return e;
        }

        private static UIElement Row(float height, params UIElement[] buttons)
        {
            var e = new UIElement();
            e.Width.Set(0f, 1f);
            e.Height.Set(height, 0f);
            float gap = 8f, n = buttons.Length;
            for (int i = 0; i < buttons.Length; i++)
            {
                // n equal buttons with a gap between them: width W/n - g(n-1)/n, left i*(width + g)
                buttons[i].Width.Set(-(gap * (n - 1)) / n, 1f / n);
                buttons[i].Left.Set(i * gap / n, i / n);
                buttons[i].VAlign = 0.5f;
                e.Append(buttons[i]);
            }
            return e;
        }

        private static UIElement PersonRow(string name, params UIElement[] buttons)
        {
            var row = new UIPanel { BackgroundColor = new Color(45, 58, 110) * 0.8f, BorderColor = Color.Black };
            row.Width.Set(0f, 1f);
            row.Height.Set(46f, 0f);
            row.SetPadding(6f);
            row.Append(new UIText(name, 0.9f) { VAlign = 0.5f, Left = StyleDimension.FromPixels(6f) });
            float right = 0f;
            for (int i = buttons.Length - 1; i >= 0; i--)
            {
                UIElement b = buttons[i];
                b.Width.Set(96f, 0f);
                b.HAlign = 1f;
                b.VAlign = 0.5f;
                b.Left.Set(-right, 0f);
                right += 104f;
                row.Append(b);
            }
            return row;
        }

        private static UITextPanel<string> SmallButton(string text, Action click)
        {
            var b = new UITextPanel<string>(text, 0.85f) { BackgroundColor = ButtonBack, BorderColor = Color.Black };
            b.Height.Set(36f, 0f);
            b.SetPadding(6f);
            Hook(b, click);
            return b;
        }

        private static UITextPanel<string> BigButton(string text, Action click)
        {
            var b = new UITextPanel<string>(text, 0.7f, large: true) { BackgroundColor = ButtonBack, BorderColor = Color.Black, VAlign = 1f };
            b.Width.Set(-10f, 0.5f);
            b.Height.Set(50f, 0f);
            b.Top.Set(-45f, 0f);
            Hook(b, click);
            return b;
        }

        private static void Hook(UIPanel b, Action click)
        {
            b.OnMouseOver += (e, el) =>
            {
                Link.Sound(12);
                b.BackgroundColor = ButtonHover;
                b.BorderColor = Colors.FancyUIFatButtonMouseOver;
            };
            b.OnMouseOut += (e, el) =>
            {
                b.BackgroundColor = ButtonBack;
                b.BorderColor = Color.Black;
            };
            b.OnLeftClick += (e, el) =>
            {
                Link.Sound(10);
                click();
            };
        }

        // A labelled value, drawn like the name / IP plates of character creation and the connect screen.
        private sealed class Plate : UIElement
        {
            private static Asset<Texture2D> _back, _hover;
            private readonly Action _click;
            private bool _sounded;

            public Plate(string label, string value, string empty, Action click)
            {
                _back = _back ?? Main.Assets.Request<Texture2D>("Images/UI/CharCreation/CategoryPanel", AssetRequestMode.ImmediateLoad);
                _hover = _hover ?? Main.Assets.Request<Texture2D>("Images/UI/CharCreation/CategoryPanelBorder", AssetRequestMode.ImmediateLoad);
                _click = click;
                Width.Set(0f, 1f);
                Height.Set(40f, 0f);
                Append(new UIText(label) { VAlign = 0.5f, Left = StyleDimension.FromPixels(10f) });
                bool none = string.IsNullOrEmpty(value);
                var v = new UIText(none ? empty : value) { VAlign = 0.5f, HAlign = 1f, TextColor = none ? Color.Gray : Color.White };
                v.Left.Set(-12f, 0f);
                Append(v);
                OnLeftClick += (e, el) =>
                {
                    Link.Sound(10);
                    _click();
                };
            }

            protected override void DrawSelf(SpriteBatch sb)
            {
                CalculatedStyle d = GetDimensions();
                Utils.DrawSplicedPanel(sb, _back.Value, (int)d.X, (int)d.Y, (int)d.Width, (int)d.Height, 10, 10, 10, 10, Color.White * 0.5f);
                if (IsMouseHovering)
                {
                    Utils.DrawSplicedPanel(sb, _hover.Value, (int)d.X, (int)d.Y, (int)d.Width, (int)d.Height, 10, 10, 10, 10, Color.White);
                    if (!_sounded) Link.Sound(12);
                    _sounded = true;
                }
                else
                {
                    _sounded = false;
                }
            }
        }
    }
}

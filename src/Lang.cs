// Texts of the panel and toasts. The language follows Terraria's (Chinese for zh-Hans, English otherwise).
// The bridge sends keys, not text: "@key\x1farg\x1farg" (an arg may itself be "@key"); see Msg() in native/src/core.cpp.
//
// Add a language: copy En, translate, and pick it in Table(). Terraria's font only has CJK glyphs when the game itself
// is set to Chinese, so the panel never mixes scripts the current font can't draw.

using System.Collections.Generic;
using Terraria.Localization;

namespace EnderLink
{
    internal static class Lang
    {
        private static readonly Dictionary<string, string> Zh = Build(new[]
        {
            // ---- panel: common
            "ui.back", "返回",
            "status.online", "EOS 已连接",
            "status.nat", "NAT：{0}",
            "status.error", "EOS {0}，正在重试",
            "status.connecting", "正在连接 EOS...",
            "status.connecting.secs", "正在连接 EOS... {0} 秒",
            "status.bridge", "联机组件没有运行（查看 bridge.log）",
            "status.bridge.version", "联机组件版本不对：{0}（应为 {1}）",
            "footer", "EnderLink v{0} · Shift+F3 打开/关闭",
            "version.old", "旧版",
            "flavor.tml", "（tModLoader）",
            "flavor.vanilla", "（原版）",
            "route.direct", "直连",
            "route.relay", "中继",
            "route.unknown", "未知",
            "nat.Open", "开放",
            "nat.Moderate", "中等",
            "nat.Strict", "严格",
            "nat.Unknown", "未知",
            "nat.?", "检测中",

            // ---- panel: join
            "join.title", "加入房间",
            "join.code", "房间号",
            "join.code.hint", "点击输入，例如 K7Q2-9FMX",
            "join.code.prompt", "输入房间号",
            "join.pass", "房间密码",
            "join.pass.hint", "没有就不填",
            "join.pass.prompt", "输入房间密码（没有就留空）",
            "join.paste", "粘贴邀请",
            "join.button", "加入",
            "join.version", "版本不一致：房主 {0}，你 {1}",
            "join.version.hint", "请和房主使用同一版本的 EnderLink。",
            "join.searching", "正在查找 {0}...",
            "join.needpw", "{0} 的房间需要密码",
            "join.found", "已找到 {0} 的房间",
            "join.help", "房主把房间号（和密码）发给你，填好后点“加入”。找到房间后会让你选择角色，然后自动连进去。",
            "host.help", "想当房主？在主菜单选 多人模式 → 主持并开始游戏，进入世界后会自动开房。",
            "host.client", "你正在别人的世界里。",

            // ---- panel: room (host)
            "room.code", "房间号",
            "room.copy", "复制房间号",
            "room.invite", "复制邀请",
            "room.pw", "房间密码",
            "room.pw.hint", "未设置（知道房间号就能进）",
            "room.pw.prompt", "设置房间密码（4-16 位字母或数字，留空=不设）",
            "room.pw.rules", "密码只对之后加入的玩家生效。",
            "room.online", "在线 {0} 人",
            "manage.players", "在线玩家 ({0})",
            "manage.players.none", "还没有人加入。",
            "manage.kick", "踢出",
            "manage.ban", "封禁",
            "manage.lock", "锁定房间：{0}",
            "option.on", "开",
            "option.off", "关",
            "manage.newcode", "更换房间号",
            "manage.banned", "封禁列表 ({0})",
            "manage.unban", "解封",

            // ---- invite text (clipboard); pasting also recognises "密码" / "password"
            "invite.code", "泰拉瑞亚 EnderLink 房间号 {0}",
            "invite.password", " 密码 {0}",

            // ---- toasts from the panel
            "toast.copied.code", "已复制房间号  {0}",
            "toast.copied.code.body", "发给好友，对方在 EnderLink 面板里填写即可",
            "toast.copied.invite", "已复制邀请",
            "toast.pw.short", "密码太短",
            "toast.pw.short.body", "至少 4 位字母或数字",
            "toast.code.short", "房间号不完整",
            "toast.code.short.body", "房间号是 8 位字母和数字",
            "toast.paste.none", "剪贴板里没有房间号",
            "toast.joining", "正在加入 {0}",
            "toast.joining.online", "找到房间后会让你选择角色",
            "toast.joining.offline", "连上 EOS 后会自动查找",
            "toast.join.ingame", "已找到房间 {0}",
            "toast.join.ingame.body", "退出当前世界回到主菜单后，会自动去加入",
            "toast.bridge.dead", "EnderLink 联机组件已退出",
            "toast.bridge.dead.body", "重启游戏；还不行请把 bridge.log 发给开发者",

            // ---- toasts from the bridge
            "room.create_failed", "创建房间失败",
            "room.created", "房间已创建  {0}",
            "room.created.body", "把房间号发给好友 · Shift+F3 打开面板",
            "room.of", "{0} 的房间",
            "code.changed", "房间号已更换  {0}",
            "code.changed.body", "旧的房间号不能再用了",
            "player.joined", "{0} 加入了你的世界",
            "player.joined.route", "连接方式：{0}",
            "player.left", "{0} 离开了",
            "player.kicked", "已踢出 {0}",
            "player.kicked.body", "对方还能再加入，封禁才能拦住",
            "player.banned", "已封禁 {0}",
            "player.banned.body", "在面板里可以解封",
            "player.unbanned", "已解封 {0}",
            "pw.set", "已设置房间密码",
            "pw.set.body", "新玩家需要输入密码 {0}",
            "pw.cleared", "已清除房间密码",
            "pw.cleared.body", "知道房间号的人都能加入",
            "lock.on", "房间已锁定",
            "lock.on.body", "不再接受新玩家，已在房间里的不受影响",
            "lock.off", "房间已解锁",
            "lock.off.body", "又可以加入了",
            "version.mismatch", "EnderLink 版本不一致",
            "version.mismatch.toast", "房主 {0}，你 {1}",
            "reject.needpw", "这个房间需要密码",
            "reject.badpw", "房间密码错误",
            "reject.password.body", "在 EnderLink 面板里填写房间密码后重试",
            "reject.locked", "房间已锁定",
            "reject.locked.body", "房主暂时不接受新玩家",
            "reject.banned", "你已被房主封禁",
            "reject.kicked", "你被房主踢出了",
            "reject.version", "EnderLink 版本不一致",
            "reject.version.body", "请和房主使用同一版本的 EnderLink",
            "reject.notfound", "房间号无效或房间已关闭",
        });

        private static readonly Dictionary<string, string> En = Build(new[]
        {
            "ui.back", "Back",
            "status.online", "Connected to EOS",
            "status.nat", "NAT: {0}",
            "status.error", "EOS {0}, retrying",
            "status.connecting", "Connecting to EOS...",
            "status.connecting.secs", "Connecting to EOS... {0}s",
            "status.bridge", "The network helper is not running (see bridge.log)",
            "status.bridge.version", "Wrong network helper version: {0} (expected {1})",
            "footer", "EnderLink v{0} · Shift+F3: show / hide",
            "version.old", "pre-0.1.0",
            "flavor.tml", " (tModLoader)",
            "flavor.vanilla", " (vanilla)",
            "route.direct", "Direct",
            "route.relay", "Relay",
            "route.unknown", "Unknown",
            "nat.Open", "Open",
            "nat.Moderate", "Moderate",
            "nat.Strict", "Strict",
            "nat.Unknown", "Unknown",
            "nat.?", "checking",

            "join.title", "Join a Room",
            "join.code", "Room code",
            "join.code.hint", "Click to enter, e.g. K7Q2-9FMX",
            "join.code.prompt", "Enter the room code",
            "join.pass", "Password",
            "join.pass.hint", "None",
            "join.pass.prompt", "Enter the room password (empty if none)",
            "join.paste", "Paste Invite",
            "join.button", "Join",
            "join.version", "Version mismatch: host {0}, you {1}",
            "join.version.hint", "Use the same EnderLink version as the host.",
            "join.searching", "Looking for {0}...",
            "join.needpw", "{0}'s room needs a password",
            "join.found", "Found {0}'s room",
            "join.help", "The host sends you the room code (and password). Once the room is found you pick a character and join automatically.",
            "host.help", "Want to host? Main menu → Multiplayer → Host & Play; the room opens once you are in the world.",
            "host.client", "You are in someone else's world.",

            "room.code", "Room code",
            "room.copy", "Copy Code",
            "room.invite", "Copy Invite",
            "room.pw", "Room password",
            "room.pw.hint", "None (anyone with the code can join)",
            "room.pw.prompt", "Room password (4-16 letters or digits, empty = none)",
            "room.pw.rules", "Only applies to players who join after this.",
            "room.online", "{0} online",
            "manage.players", "Players ({0})",
            "manage.players.none", "Nobody has joined yet.",
            "manage.kick", "Kick",
            "manage.ban", "Ban",
            "manage.lock", "Lock Room: {0}",
            "option.on", "ON",
            "option.off", "OFF",
            "manage.newcode", "New Room Code",
            "manage.banned", "Banned ({0})",
            "manage.unban", "Unban",

            "invite.code", "Terraria EnderLink room {0}",
            "invite.password", " password {0}",

            "toast.copied.code", "Copied room code  {0}",
            "toast.copied.code.body", "Friends enter it in their EnderLink panel",
            "toast.copied.invite", "Copied invite",
            "toast.pw.short", "Password too short",
            "toast.pw.short.body", "At least 4 letters or digits",
            "toast.code.short", "Incomplete room code",
            "toast.code.short.body", "Room codes are 8 letters and digits",
            "toast.paste.none", "No room code in the clipboard",
            "toast.joining", "Joining {0}",
            "toast.joining.online", "You pick a character once the room is found",
            "toast.joining.offline", "Searches once EOS is connected",
            "toast.join.ingame", "Found room {0}",
            "toast.join.ingame.body", "Leave this world to join it",
            "toast.bridge.dead", "The EnderLink network helper stopped",
            "toast.bridge.dead.body", "Restart the game; if it keeps happening, send bridge.log to the developer",

            "room.create_failed", "Couldn't create the room",
            "room.created", "Room created  {0}",
            "room.created.body", "Share it with friends · Shift+F3: panel",
            "room.of", "{0}'s room",
            "code.changed", "Room code changed  {0}",
            "code.changed.body", "The old code no longer works",
            "player.joined", "{0} joined your world",
            "player.joined.route", "Connection: {0}",
            "player.left", "{0} left",
            "player.kicked", "Kicked {0}",
            "player.kicked.body", "They can rejoin unless banned",
            "player.banned", "Banned {0}",
            "player.banned.body", "Unban in the panel",
            "player.unbanned", "Unbanned {0}",
            "pw.set", "Room password set",
            "pw.set.body", "New players need {0}",
            "pw.cleared", "Room password cleared",
            "pw.cleared.body", "Anyone with the room code can join",
            "lock.on", "Room locked",
            "lock.on.body", "No new players; those inside can stay",
            "lock.off", "Room unlocked",
            "lock.off.body", "Players can join again",
            "version.mismatch", "EnderLink version mismatch",
            "version.mismatch.toast", "Host {0}, you {1}",
            "reject.needpw", "This room needs a password",
            "reject.badpw", "Wrong room password",
            "reject.password.body", "Enter the password in the EnderLink panel and join again",
            "reject.locked", "Room is locked",
            "reject.locked.body", "The host isn't accepting new players",
            "reject.banned", "You were banned by the host",
            "reject.kicked", "You were kicked by the host",
            "reject.version", "EnderLink version mismatch",
            "reject.version.body", "Use the same EnderLink version as the host",
            "reject.notfound", "Invalid room code or the room has closed",
        });

        public static bool Chinese
        {
            get
            {
                try
                {
                    return Language.ActiveCulture != null && Language.ActiveCulture.Name.StartsWith("zh");
                }
                catch
                {
                    return false;
                }
            }
        }

        public static string T(string key, params object[] args)
        {
            Dictionary<string, string> table = Chinese ? Zh : En;
            if (!table.TryGetValue(key, out string s) && !En.TryGetValue(key, out s)) s = key;
            for (int i = 0; i < args.Length; i++) s = s.Replace("{" + i + "}", args[i]?.ToString() ?? "");
            return s;
        }

        // "@key\x1farg..." from the bridge -> text; anything else is shown as it is
        public static string Msg(string m)
        {
            if (string.IsNullOrEmpty(m) || m[0] != '@') return m ?? "";
            string[] parts = m.Substring(1).Split('\x1f');
            var args = new object[parts.Length - 1];
            for (int i = 1; i < parts.Length; i++) args[i - 1] = parts[i].StartsWith("@") ? Msg(parts[i]) : parts[i];
            if (parts[0] == "version.mismatch.toast" && args.Length == 2)
            {
                VersionPair(args[0] as string, args[1] as string, out string host, out string mine);
                return T(parts[0], host, mine);
            }
            return T(parts[0], args);
        }

        // Room versions as the bridge compares them: "0.1.0" (vanilla) or "0.1.0-tml" (tModLoader); "" = older than
        // 0.1.0. Shown as "v0.1.0", with the game named only when the two differ in it.
        public static void VersionPair(string host, string mine, out string hostText, out string mineText)
        {
            bool hostTml = (host ?? "").EndsWith("-tml"), mineTml = (mine ?? "").EndsWith("-tml");
            string Show(string v, bool tml)
            {
                if (string.IsNullOrEmpty(v)) return T("version.old");
                string s = "v" + (tml ? v.Substring(0, v.Length - 4) : v);
                return hostTml != mineTml ? s + T(tml ? "flavor.tml" : "flavor.vanilla") : s;
            }
            hostText = Show(host, hostTml);
            mineText = Show(mine, mineTml);
        }

        private static Dictionary<string, string> Build(string[] kv)
        {
            var d = new Dictionary<string, string>();
            for (int i = 0; i + 1 < kv.Length; i += 2) d[kv[i]] = kv[i + 1];
            return d;
        }
    }
}

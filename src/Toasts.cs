// Toasts, drawn in the style of Terraria's own in-game popups (achievement unlocked, "wants to join"):
// the inventory panel background (Utils.DrawInvBG) and the game's bordered mouse-text font. Stacked at the bottom
// centre, above where vanilla's popups appear; drawn from Main.OnPostDraw so they also show in the main menu.

using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;

namespace EnderLink
{
    internal static class Toasts
    {
        private sealed class Toast
        {
            public string Kind, Title, Body;
            public double Born;
        }

        private const double Life = 6.0, FadeIn = 0.2, FadeOut = 0.6;
        private const int Max = 5;
        private static readonly List<Toast> List = new List<Toast>();
        private static readonly Stopwatch Clock = Stopwatch.StartNew();

        public static void Add(string kind, string title, string body)
        {
            lock (List)
            {
                List.Insert(0, new Toast { Kind = kind ?? "info", Title = title ?? "", Body = body ?? "", Born = Clock.Elapsed.TotalSeconds });
                while (List.Count > Max) List.RemoveAt(List.Count - 1);
            }
        }

        public static void Draw(SpriteBatch sb)
        {
            double now = Clock.Elapsed.TotalSeconds;
            Toast[] items;
            lock (List)
            {
                List.RemoveAll(t => now - t.Born > Life);
                if (List.Count == 0) return;
                items = List.ToArray();
            }
            var font = FontAssets.MouseText.Value;
            float sw = Main.screenWidth / Main.UIScale, sh = Main.screenHeight / Main.UIScale;
            // In game: bottom centre, above vanilla's popups (screenHeight - 40). In menus the bottom holds the
            // Back / Create buttons, so stack down from the top instead (over the logo only).
            bool down = Main.gameMenu;
            float edge = down ? 8f : sh - 130f;
            foreach (Toast t in items)
            {
                double age = now - t.Born;
                float a = (float)(age < FadeIn ? age / FadeIn : age > Life - FadeOut ? (Life - age) / FadeOut : 1.0);
                if (a <= 0f) continue;
                const float titleScale = 0.95f, bodyScale = 0.8f;
                Vector2 ts = font.MeasureString(t.Title) * titleScale;
                Vector2 bs = t.Body.Length > 0 ? font.MeasureString(t.Body) * bodyScale : Vector2.Zero;
                float w = System.Math.Max(ts.X, bs.X) + 36f;
                float h = ts.Y + (t.Body.Length > 0 ? bs.Y - 2f : 0f) + 14f;
                var r = new Rectangle((int)(sw / 2f - w / 2f), (int)(down ? edge : edge - h), (int)w, (int)h);
                Utils.DrawInvBG(sb, r, Background(t.Kind) * a);
                Color title = new Color(Main.mouseTextColor, Main.mouseTextColor, (byte)(Main.mouseTextColor / 5), Main.mouseTextColor);
                if (t.Kind == "error") title = new Color(255, 120, 110);
                Utils.DrawBorderString(sb, t.Title, new Vector2(sw / 2f, r.Y + 8f), title * a, titleScale, 0.5f);
                if (t.Body.Length > 0)
                    Utils.DrawBorderString(sb, t.Body, new Vector2(sw / 2f, r.Y + 6f + ts.Y), Color.White * a, bodyScale, 0.5f);
                edge += down ? h + 6f : -(h + 6f);
            }
        }

        private static Color Background(string kind)
        {
            switch (kind)
            {
                case "error": return new Color(150, 50, 50) * 0.7f;
                case "leave": return new Color(70, 70, 90) * 0.6f;
                case "join":
                case "found":
                case "room": return new Color(64, 109, 164) * 0.75f;
                default: return new Color(64, 109, 164) * 0.5f;
            }
        }
    }
}

// The bridge's state snapshot ("key\tvalue" lines, see PushState in native/src/pump.cpp).

using System.Collections.Generic;

namespace EnderLink
{
    internal sealed class BridgeState
    {
        public sealed class Player
        {
            public string Name, Route, Puid;
        }

        public sealed class Banned
        {
            public string Puid, Name;
        }

        public sealed class Joining
        {
            public string Code, Status, Host, HostVersion;  // Status: searching | found | version
            public bool NeedPassword;
        }

        public string Raw = "";
        public string Status = "connecting";  // connecting | online | error
        public string Version = "";
        public int Waited;
        public string Error = "";
        public string Nat = "?";
        public bool Hosting;
        public string Code = "", Motd = "", Password = "";
        public bool Locked;
        public readonly List<Player> Players = new List<Player>();
        public readonly List<Banned> BannedPlayers = new List<Banned>();
        public Joining Join;

        public static BridgeState Parse(string raw)
        {
            var s = new BridgeState { Raw = raw };
            foreach (string line in raw.Split('\n'))
            {
                int tab = line.IndexOf('\t');
                if (tab < 0) continue;
                string k = line.Substring(0, tab);
                string[] v = line.Substring(tab + 1).Split('\t');
                string a = v[0];
                switch (k)
                {
                    case "status": s.Status = a; break;
                    case "version": s.Version = a; break;
                    case "waited": int.TryParse(a, out s.Waited); break;
                    case "error": s.Error = a; break;
                    case "nat": s.Nat = a; break;
                    case "hosting": s.Hosting = a == "1"; break;
                    case "code": s.Code = a; break;
                    case "motd": s.Motd = a; break;
                    case "password": s.Password = a; break;
                    case "locked": s.Locked = a == "1"; break;
                    case "player":
                        s.Players.Add(new Player { Name = a, Route = At(v, 1), Puid = At(v, 2) });
                        break;
                    case "banned":
                        s.BannedPlayers.Add(new Banned { Puid = a, Name = At(v, 1) });
                        break;
                    case "joining":
                        s.Join = new Joining { Code = a, Status = At(v, 1), NeedPassword = At(v, 2) == "1", Host = At(v, 3), HostVersion = At(v, 4) };
                        break;
                }
            }
            return s;
        }

        private static string At(string[] v, int i) => i < v.Length ? v[i] : "";
    }
}

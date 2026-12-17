using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Pscht_QoL
{
    /// <summary>Kisten-Inhalt als Liste beim Draufschauen, ohne die Kiste zu öffnen.</summary>
    internal static class ChestContents
    {
        private static Container _last;
        private static float _time = -1f;
        private static string _text = "";

        /// <summary>Setzt die Liste zwischen Kistenname und Tasten-Hinweise.</summary>
        internal static string Insert(Container c, string hover)
        {
            if (!Cfg.ChestContentsEnabled.Value || string.IsNullOrEmpty(hover)) return hover;
            string list = Get(c);
            if (list.Length == 0) return hover;
            int i = hover.IndexOf('\n');
            return i < 0 ? hover + "\n" + list : hover.Substring(0, i) + "\n" + list + hover.Substring(i);
        }

        private static string Get(Container c)
        {
            // wird jedes Bild aufgerufen, darum kurz merken
            if (c == _last && UnityEngine.Time.time - _time < 0.3f) return _text;
            _last = c;
            _time = UnityEngine.Time.time;
            return _text = Build(c);
        }

        private static string Build(Container c)
        {
            var inv = c.GetInventory();
            if (inv == null || inv.NrOfItems() == 0) return "";
            var player = Player.m_localPlayer;
            if (player == null || !Util.CanAccess(c, player.GetPlayerID())) return "";   // private Kiste eines anderen
            if (c.m_checkGuardStone && !PrivateArea.CheckAccess(c.transform.position, 0f, false)) return "";

            var sums = new Dictionary<string, int>();
            foreach (var it in inv.GetAllItems())
            {
                if (it?.m_shared == null) continue;
                sums.TryGetValue(it.m_shared.m_name, out int n);
                sums[it.m_shared.m_name] = n + it.m_stack;
            }
            int max = Cfg.ChestContentsLines.Value;
            var sb = new StringBuilder("<size=80%>");
            int shown = 0;
            foreach (var kv in sums.OrderByDescending(k => k.Value))
            {
                if (shown == max) break;
                if (shown++ > 0) sb.Append('\n');
                sb.Append("<color=#FFD700>").Append(kv.Value).Append("×</color> ").Append(Localization.instance.Localize(kv.Key));
            }
            if (sums.Count > shown)
                sb.Append("\n<color=#BBBBBB>+ ").Append(sums.Count - shown).Append(L.T(" weitere", " more")).Append("</color>");
            return sb.Append("</size>").ToString();
        }
    }
}

using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Pscht_QoL
{
    /// <summary>
    /// Kisten-Suche: Taste (Standard J) → Item-Namen eingeben (oder im Inventar auf ein Item zeigen).
    /// Alle Kisten im Umkreis, in denen es liegt, leuchten kurz auf, mit Name und Anzahl darüber.
    /// </summary>
    internal static class ChestSearch
    {
        private class Mark { public GameObject Go; public TextMeshPro Text; public float Until; }
        private static readonly List<Mark> Marks = new List<Mark>();

        internal static void HandleInput()
        {
            if (Marks.Count > 0) UpdateMarks();
            var player = Player.m_localPlayer;
            if (player == null || !Cfg.ChestSearchEnabled.Value || Util.InputBlocked()) return;
            if (!Cfg.ChestSearchKey.Value.IsDown()) return;

            // Inventar offen + Maus auf einem Item → genau dieses Item suchen
            var gui = InventoryGui.instance;
            if (gui != null && InventoryGui.IsVisible())
            {
                var item = ChestFeatures.HoveredItem(gui, out _);
                if (item != null) { Search(player, Localize(item.m_shared.m_name), item.m_shared.m_name); return; }
            }
            if (TextInput.instance != null)
                TextInput.instance.RequestText(new SearchReceiver(), L.T("Kisten durchsuchen (Item-Name)", "Search chests (item name)"), 40);
        }

        private static string Localize(string token) =>
            Localization.instance != null ? Localization.instance.Localize(token) : token;

        /// <summary>exactToken: nur genau dieses Item; sonst Teil des Namens (deutsch oder englisch/Prefab).</summary>
        internal static void Search(Player player, string text, string exactToken = null)
        {
            ClearMarks();
            text = (text ?? "").Trim();
            if (text.Length == 0) return;

            var found = new List<KeyValuePair<Container, int>>();
            string shownName = text;
            int total = 0;
            foreach (var c in ContainerTracker.Query(player, Cfg.ChestSearchRange.Value))
            {
                int count = 0;
                foreach (var it in c.GetInventory().GetAllItems())
                {
                    if (!Matches(it, text, exactToken)) continue;
                    count += it.m_stack;
                    shownName = Localize(it.m_shared.m_name);
                }
                if (count <= 0) continue;
                found.Add(new KeyValuePair<Container, int>(c, count));
                total += count;
            }

            if (found.Count == 0)
            {
                player.Message(MessageHud.MessageType.Center, L.T("Nichts gefunden: ", "Nothing found: ") + text);
                return;
            }
            bool single = exactToken != null || AllSameItem(found, text, exactToken);
            foreach (var kv in found)
                AddMark(kv.Key, single ? shownName + "  ×" + kv.Value : text + "  ×" + kv.Value);

            string kisten = found.Count == 1 ? L.T("1 Kiste", "1 chest") : found.Count + L.T(" Kisten", " chests");
            player.Message(MessageHud.MessageType.Center, (single ? shownName : text) + ": " + kisten + L.T(" (zusammen ", " (total ") + total + ")");
        }

        private static bool Matches(ItemDrop.ItemData it, string text, string exactToken)
        {
            if (it?.m_shared == null) return false;
            if (exactToken != null) return it.m_shared.m_name == exactToken;
            if (Localize(it.m_shared.m_name).IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            string prefab = it.m_dropPrefab != null ? it.m_dropPrefab.name : "";
            return prefab.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool AllSameItem(List<KeyValuePair<Container, int>> found, string text, string exactToken)
        {
            string name = null;
            foreach (var kv in found)
                foreach (var it in kv.Key.GetInventory().GetAllItems())
                {
                    if (!Matches(it, text, exactToken)) continue;
                    if (name == null) name = it.m_shared.m_name;
                    else if (name != it.m_shared.m_name) return false;
                }
            return true;
        }

        // ---------- Markierung: Licht + Schrift über der Kiste ----------

        private static void AddMark(Container c, string label)
        {
            var col = new Color(1f, 0.75f, 0.15f);
            float secs = Cfg.ChestSearchSeconds.Value;
            ChestHighlight.Flash(c, col, secs);   // ganze Kiste leuchtet (wie beim Hammer-Hervorheben)

            var go = new GameObject("aioqol_chestsearch");
            go.transform.position = c.transform.position + Vector3.up * 0.5f;

            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.75f, 0.2f);
            light.range = 6f;
            light.intensity = 6f;

            var textGo = new GameObject("label");
            textGo.transform.SetParent(go.transform, false);
            textGo.transform.localPosition = Vector3.up * 1.8f;
            var tmp = textGo.AddComponent<TextMeshPro>();
            var font = ChestSign.GetFont();
            if (font != null) tmp.font = font;
            tmp.text = label;
            tmp.fontSize = 5f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(1f, 0.85f, 0.3f);
            tmp.outlineWidth = 0.25f;
            tmp.outlineColor = new Color32(30, 15, 0, 255);
            tmp.rectTransform.sizeDelta = new Vector2(12f, 2f);

            Marks.Add(new Mark { Go = go, Text = tmp, Until = Time.time + secs });
        }

        private static void UpdateMarks()
        {
            var cam = Utils.GetMainCamera();
            for (int i = Marks.Count - 1; i >= 0; i--)
            {
                var m = Marks[i];
                if (m.Go == null || Time.time > m.Until) { if (m.Go != null) UnityEngine.Object.Destroy(m.Go); Marks.RemoveAt(i); continue; }
                // Licht pulsiert leicht, Schrift schaut immer zur Kamera
                var light = m.Go.GetComponent<Light>();
                if (light != null) light.intensity = 5f + 2.5f * Mathf.Sin(Time.time * 5f);
                if (cam != null && m.Text != null)
                    m.Text.transform.rotation = Quaternion.LookRotation(m.Text.transform.position - cam.transform.position);
            }
        }

        private static void ClearMarks()
        {
            foreach (var m in Marks) if (m.Go != null) UnityEngine.Object.Destroy(m.Go);
            Marks.Clear();
        }

        private class SearchReceiver : TextReceiver
        {
            public string GetText() => "";
            public void SetText(string text)
            {
                var p = Player.m_localPlayer;
                if (p != null) Search(p, text);
            }
        }
    }
}

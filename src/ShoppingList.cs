using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace Pscht_QoL
{
    /// <summary>
    /// Einkaufsliste: Taste (Standard B) merkt das gewählte Rezept (Herstellen/Aufwerten) oder das gewählte Bauteil (Hammer).
    /// Rechts unter der Minikarte steht, was dafür noch fehlt (Kisten mitgezählt, wenn "Material aus Kisten" an ist).
    /// Gespeichert am Charakter. Hergestelltes/Gebautes verschwindet von selbst von der Liste.
    /// </summary>
    internal static class ShoppingList
    {
        private const string SaveKey = "aioqol_shoplist";

        private class Entry
        {
            public char Kind;        // R = Rezept, U = Aufwerten an einer Veredelungs-Station, P = Bauteil
            public string Id;        // Rezept-Name bzw. Prefab-Name
            public int Quality;      // Ziel-Stufe (Bauteil: 1)
            public int Count;
        }

        private class Line { public Sprite Icon; public string Text; public string Amount; public Color Color; }

        private static readonly List<Entry> Entries = new List<Entry>();
        private static readonly List<Line> Head = new List<Line>();
        private static readonly List<Line> Needs = new List<Line>();
        private static Player _loadedFor;
        private static float _next;

        // ---------- Laden / Speichern (am Charakter) ----------

        private static void EnsureLoaded(Player p)
        {
            if (_loadedFor == p) return;
            _loadedFor = p;
            _next = 0f;
            Entries.Clear(); Head.Clear(); Needs.Clear();
            if (!p.m_customData.TryGetValue(SaveKey, out var s) || string.IsNullOrEmpty(s)) return;
            foreach (var part in s.Split('\n'))
            {
                var f = part.Split('\t');
                if (f.Length < 4 || f[0].Length != 1 || !int.TryParse(f[2], out int q) || !int.TryParse(f[3], out int n) || n <= 0) continue;
                Entries.Add(new Entry { Kind = f[0][0], Id = f[1], Quality = q, Count = n });
            }
        }

        private static void Save(Player p)
        {
            _next = 0f;   // Anzeige gleich neu berechnen
            if (Entries.Count == 0) { p.m_customData.Remove(SaveKey); return; }
            var sb = new StringBuilder();
            foreach (var e in Entries)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(e.Kind).Append('\t').Append(e.Id).Append('\t').Append(e.Quality).Append('\t').Append(e.Count);
            }
            p.m_customData[SaveKey] = sb.ToString();
        }

        // ---------- Tasten ----------

        /// <summary>Wird gerade in ein Suchfeld getippt (z.B. im Bau-Menü)?</summary>
        internal static bool Typing()
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            var go = es != null ? es.currentSelectedGameObject : null;
            if (go == null) return false;
            var tmp = go.GetComponent<TMP_InputField>();
            if (tmp != null && tmp.isFocused) return true;
            var old = go.GetComponent<UnityEngine.UI.InputField>();
            return old != null && old.isFocused;
        }

        internal static void HandleInput()
        {
            var p = Player.m_localPlayer;
            if (p == null || !Cfg.ShopEnabled.Value) return;
            bool add = Cfg.ShopKey.Value.IsDown(), remove = Cfg.ShopRemoveKey.Value.IsDown();
            if (!add && !remove) return;
            if (Util.InputBlocked() || Typing()) return;
            EnsureLoaded(p);

            var sel = Selected(p, out int count);
            if (remove)
            {
                if (sel != null)
                {
                    int gone = Entries.RemoveAll(e => Same(e, sel));
                    p.Message(MessageHud.MessageType.Center, (gone > 0 ? L.T("Von der Einkaufsliste genommen: ", "Removed from the shopping list: ") : L.T("Nicht auf der Einkaufsliste: ", "Not on the shopping list: ")) + Title(sel));
                }
                else
                {
                    if (Entries.Count == 0) return;
                    Entries.Clear();
                    p.Message(MessageHud.MessageType.Center, L.T("Einkaufsliste geleert", "Shopping list cleared"));
                }
                Save(p);
                return;
            }

            if (sel == null)
            {
                p.Message(MessageHud.MessageType.Center, L.T("Einkaufsliste: erst ein Rezept oder mit dem Hammer ein Bauteil auswählen", "Shopping list: first select a recipe or, with the hammer, a piece"));
                return;
            }
            var mats = new List<KeyValuePair<ItemDrop, int>>();
            AddNeeds(p, sel, mats);
            if (mats.Count == 0) { p.Message(MessageHud.MessageType.Center, L.T("Dafür braucht man kein Material", "This needs no materials")); return; }

            var there = Entries.Find(e => Same(e, sel));
            if (there == null) { there = sel; there.Count = 0; Entries.Add(there); }
            there.Count = Mathf.Min(there.Count + Mathf.Max(1, count), 999);
            Save(p);
            p.Message(MessageHud.MessageType.Center, L.T("Auf der Einkaufsliste: ", "On the shopping list: ") + there.Count + "× " + Title(there));
        }

        private static bool Same(Entry a, Entry b) => a.Kind == b.Kind && a.Quality == b.Quality && a.Id == b.Id;

        /// <summary>Was ist gerade ausgewählt? Inventar offen: Rezept, sonst Bauteil in der Hand / im Bau-Menü.</summary>
        private static Entry Selected(Player p, out int count)
        {
            count = 1;
            var gui = InventoryGui.instance;
            if (gui != null && InventoryGui.IsVisible())
            {
                if (!gui.InCraftTab() && !gui.InUpradeTab()) return null;
                var pair = CraftAmount.SelectedPair(gui);
                var recipe = CraftAmount.RecipeOf(pair);
                if (recipe == null || recipe.m_item == null) return null;
                var item = CraftAmount.DataOf(pair);
                int q = item == null ? 1 : item.m_quality + 1;
                var station = p.GetCurrentCraftingStation();
                bool upgrader = station != null && station.m_upgrader;
                if (item != null && !upgrader && q > recipe.m_item.m_itemData.m_shared.m_maxQuality) return null;   // schon höchste Stufe
                if (item == null && station != null && Cfg.CraftAmountField.Value) count = CraftAmount.Amount;
                return new Entry { Kind = upgrader ? 'U' : 'R', Id = recipe.name, Quality = q, Count = 1 };
            }

            if (!p.InPlaceMode()) return null;
            Piece piece = null;
            if (Hud.IsPieceSelectionVisible()) piece = Util.GetField(Hud.instance, "m_hoveredPiece") as Piece;
            if (piece == null) piece = p.GetSelectedPiece();
            if (piece == null || piece.m_repairPiece) return null;
            return new Entry { Kind = 'P', Id = Util.PrefabName(piece.gameObject), Quality = 1, Count = 1 };
        }

        // ---------- Nachschlagen ----------

        private static Recipe FindRecipe(string name) =>
            ObjectDB.instance != null ? ObjectDB.instance.m_recipes.Find(r => r != null && r.name == name) : null;

        private static Piece FindPiece(string name)
        {
            var go = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(name) : null;
            return go != null ? go.GetComponent<Piece>() : null;
        }

        private static string Loc(string s) => Localization.instance != null ? Localization.instance.Localize(s) : s;

        private static string Title(Entry e)
        {
            if (e.Kind == 'P') { var pc = FindPiece(e.Id); return pc != null ? Loc(pc.m_name) : e.Id; }
            var r = FindRecipe(e.Id);
            if (r == null || r.m_item == null) return e.Id;
            return Loc(r.m_item.m_itemData.m_shared.m_name) + (e.Quality > 1 ? L.T(" (Stufe ", " (level ") + e.Quality + ")" : "");
        }

        private static Sprite Icon(Entry e)
        {
            if (e.Kind == 'P') { var pc = FindPiece(e.Id); return pc != null ? pc.m_icon : null; }
            var r = FindRecipe(e.Id);
            var icons = r != null && r.m_item != null ? r.m_item.m_itemData.m_shared.m_icons : null;
            return icons != null && icons.Length > 0 ? icons[0] : null;
        }

        /// <summary>Material eines Eintrags (mal Anzahl) zur Liste dazurechnen.</summary>
        private static void AddNeeds(Player p, Entry e, List<KeyValuePair<ItemDrop, int>> sum)
        {
            Piece.Requirement[] reqs = null;
            bool onlyOne = false;
            if (e.Kind == 'P')
            {
                var pc = FindPiece(e.Id);
                if (pc != null) reqs = pc.m_resources;
            }
            else
            {
                var r = FindRecipe(e.Id);
                if (r != null) { reqs = r.m_resources; onlyOne = r.m_requireOnlyOneIngredient; }
            }
            if (reqs == null) return;

            ItemDrop best = null; int bestNeed = 0; float bestPart = -1f;
            foreach (var req in reqs)
            {
                if (req == null || req.m_resItem == null) continue;
                if (e.Kind != 'P' && req.m_upgraderResource != (e.Kind == 'U')) continue;
                int need = req.GetAmount(e.Quality) * Mathf.Max(1, e.Count);
                if (need <= 0) continue;
                if (!onlyOne) { Sum(sum, req.m_resItem, need); continue; }
                // "eine Zutat reicht": die nehmen, von der am meisten da ist
                float part = Have(p, req.m_resItem) / (float)need;
                if (part > bestPart) { bestPart = part; best = req.m_resItem; bestNeed = need; }
            }
            if (best != null) Sum(sum, best, bestNeed);
        }

        private static void Sum(List<KeyValuePair<ItemDrop, int>> sum, ItemDrop item, int need)
        {
            string name = item.m_itemData.m_shared.m_name;
            int i = sum.FindIndex(k => k.Key.m_itemData.m_shared.m_name == name);
            if (i < 0) sum.Add(new KeyValuePair<ItemDrop, int>(item, need));
            else sum[i] = new KeyValuePair<ItemDrop, int>(sum[i].Key, sum[i].Value + need);
        }

        /// <summary>Inventar + Kisten in der Nähe (die Kisten zählt CraftFromContainers über CountItems mit).</summary>
        private static int Have(Player p, ItemDrop item) => p.GetInventory().CountItems(item.m_itemData.m_shared.m_name);

        // ---------- Anzeige vorbereiten (2x pro Sekunde) ----------

        internal static void Tick()
        {
            var p = Player.m_localPlayer;
            if (p == null) { _loadedFor = null; return; }
            if (!Cfg.ShopEnabled.Value) return;
            EnsureLoaded(p);
            if (Time.time < _next) return;
            _next = Time.time + 0.5f;
            Head.Clear(); Needs.Clear();
            if (Entries.Count == 0) return;

            var sum = new List<KeyValuePair<ItemDrop, int>>();
            foreach (var e in Entries)
            {
                Head.Add(new Line { Icon = Icon(e), Text = Title(e), Amount = "×" + e.Count, Color = new Color(1f, 0.82f, 0.45f) });
                AddNeeds(p, e, sum);
            }
            foreach (var kv in sum)
            {
                int have = Have(p, kv.Key);
                var icons = kv.Key.m_itemData.m_shared.m_icons;
                Needs.Add(new Line
                {
                    Icon = icons != null && icons.Length > 0 ? icons[0] : null,
                    Text = Loc(kv.Key.m_itemData.m_shared.m_name),
                    Amount = have + "/" + kv.Value,
                    Color = have >= kv.Value ? new Color(0.5f, 0.95f, 0.4f) : have > 0 ? new Color(1f, 0.85f, 0.35f) : new Color(1f, 0.45f, 0.4f),
                });
            }
        }

        // ---------- Zeichnen ----------

        private static GUIStyle _text, _amount, _title;

        internal static void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (!Cfg.ShopEnabled.Value || Head.Count == 0 || Player.m_localPlayer == null) return;
            if (InventoryGui.IsVisible() || Minimap.IsOpen() || Menu.IsVisible()) return;
            if (Hud.instance != null && Util.Call(Hud.instance, "IsVisible") is bool vis && !vis) return;

            if (_text == null)
            {
                _text = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip };
                _amount = new GUIStyle(_text) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold };
                _title = new GUIStyle(_text) { fontStyle = FontStyle.Bold };
            }

            float scale = Screen.height / 1080f * Cfg.ShopScale.Value / 100f;
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            try
            {
                float sw = Screen.width / scale, sh = Screen.height / scale;
                const float W = 270f, Row = 24f, Pad = 8f;
                float h = Pad * 2 + Row + (Head.Count + Needs.Count) * Row + 8f;
                float x = Cfg.ShopLeft.Value ? 12f : sw - W - 12f;
                float y = Mathf.Clamp(sh * 0.30f, 12f, Mathf.Max(12f, sh - h - 12f));

                Fill(new Rect(x, y, W, h), new Color(0f, 0f, 0f, 0.45f));
                float cy = y + Pad;
                Label(new Rect(x + Pad, cy, W - Pad * 2, Row), L.T("Einkaufsliste", "Shopping list"), _title, Color.white);
                cy += Row;
                foreach (var l in Head) { DrawLine(l, x + Pad, cy, W - Pad * 2, Row); cy += Row; }
                Fill(new Rect(x + Pad, cy + 3f, W - Pad * 2, 1f), new Color(1f, 1f, 1f, 0.3f));
                cy += 8f;
                foreach (var l in Needs) { DrawLine(l, x + Pad, cy, W - Pad * 2, Row); cy += Row; }
            }
            finally { GUI.matrix = old; }
        }

        private static void DrawLine(Line l, float x, float y, float w, float h)
        {
            DrawIcon(new Rect(x, y + 1f, 22f, 22f), l.Icon);
            float aw = _amount.CalcSize(new GUIContent(l.Amount)).x + 4f;
            Label(new Rect(x + 27f, y, w - 27f - aw, h), l.Text, _text, Color.white);
            Label(new Rect(x + w - aw, y, aw, h), l.Amount, _amount, l.Color);
        }

        private static void Label(Rect r, string text, GUIStyle style, Color color)
        {
            style.normal.textColor = new Color(0f, 0f, 0f, 0.8f);
            GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), text, style);
            style.normal.textColor = color;
            GUI.Label(r, text, style);
        }

        private static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private static void DrawIcon(Rect r, Sprite s)
        {
            if (s == null || s.texture == null) return;
            var tr = s.textureRect;
            GUI.DrawTextureWithTexCoords(r, s.texture, new Rect(tr.x / s.texture.width, tr.y / s.texture.height, tr.width / s.texture.width, tr.height / s.texture.height));
        }

        // ---------- Erledigt: von der Liste nehmen ----------

        private static void Done(Player p, bool isPiece, string id, int quality, int count)
        {
            if (count <= 0 || Entries.Count == 0) return;
            var e = Entries.Find(a => (a.Kind == 'P') == isPiece && a.Quality == quality && a.Id == id);
            if (e == null) return;
            e.Count -= count;
            if (e.Count <= 0)
            {
                Entries.Remove(e);
                p.Message(MessageHud.MessageType.TopLeft, L.T("Einkaufsliste erledigt: ", "Shopping list done: ") + Title(e));
            }
            Save(p);
        }

        internal static void Placed(Player p, Piece piece)
        {
            if (p == null || p != Player.m_localPlayer || piece == null || !Cfg.ShopEnabled.Value) return;
            EnsureLoaded(p);
            Done(p, true, Util.PrefabName(piece.gameObject), 1, 1);
        }

        internal class CraftState { public Recipe Recipe; public int Quality, Times, Before; }

        internal static CraftState BeforeCraft(InventoryGui gui, Player p)
        {
            if (p == null || !Cfg.ShopEnabled.Value) return null;
            EnsureLoaded(p);
            if (Entries.Count == 0) return null;
            var r = Util.GetField(gui, "m_craftRecipe") as Recipe;
            if (r == null || r.m_item == null) return null;
            var up = Util.GetField(gui, "m_craftUpgradeItem") as ItemDrop.ItemData;
            bool multi = Util.GetField(gui, "m_multiCrafting") is bool b && b;
            var st = new CraftState { Recipe = r, Quality = up == null ? 1 : up.m_quality + 1, Times = multi ? gui.m_multiCraftAmount : 1 };
            st.Before = Own(p, st);
            return st;
        }

        /// <summary>Nur wenn wirklich etwas dazugekommen ist (nicht bei vollem Inventar oder fehlgeschlagener Veredelung).</summary>
        internal static void AfterCraft(Player p, CraftState st)
        {
            if (st != null && Own(p, st) > st.Before) Done(p, false, st.Recipe.name, st.Quality, st.Times);
        }

        private static int Own(Player p, CraftState st)
        {
            int n = 0;
            string name = st.Recipe.m_item.m_itemData.m_shared.m_name;
            bool exact = st.Quality > 1;
            foreach (var it in p.GetInventory().GetAllItems())
                if (it?.m_shared != null && it.m_shared.m_name == name && (!exact || it.m_quality == st.Quality)) n += it.m_stack;
            return n;
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.PlacePiece))]
    internal static class Player_PlacePiece_ShoppingList
    {
        private static void Postfix(Player __instance, object[] __args)
        {
            try { ShoppingList.Placed(__instance, __args[0] as Piece); }
            catch (Exception e) { Plugin.LogWarn("Einkaufsliste: " + e.Message); }
        }
    }

    [HarmonyPatch(typeof(InventoryGui), "DoCrafting")]
    internal static class InventoryGui_DoCrafting_ShoppingList
    {
        private static void Prefix(InventoryGui __instance, object[] __args, out ShoppingList.CraftState __state)
        {
            __state = null;
            try { __state = ShoppingList.BeforeCraft(__instance, __args[0] as Player); }
            catch (Exception e) { Plugin.LogWarn("Einkaufsliste: " + e.Message); }
        }

        private static void Postfix(object[] __args, ShoppingList.CraftState __state)
        {
            try { ShoppingList.AfterCraft(__args[0] as Player, __state); }
            catch (Exception e) { Plugin.LogWarn("Einkaufsliste: " + e.Message); }
        }
    }
}

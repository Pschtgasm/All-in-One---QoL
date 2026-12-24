using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace Pscht_QoL
{
    /// <summary>
    /// Ausrüstungs-Sets: Strg+1–4 legt ein Set an, mit Shift dazu wird die aktuelle Ausrüstung als Set gespeichert.
    /// Gemerkt werden Prefab, Stufe und Variante (am Charakter). Rüstung, Hilfsmittel und Schmuck werden genau wie gespeichert
    /// angelegt (leere Plätze werden abgelegt); Waffen, Gürtel, Zubehör und Munition bleiben, wenn das Set dafür nichts enthält.
    /// </summary>
    internal static class GearSets
    {
        internal const int Count = 4;
        private const string SaveKey = "aioqol_set";

        private static readonly string[] Worn = { "m_helmetItem", "m_chestItem", "m_legItem", "m_shoulderItem", "m_utilityItem", "m_trinketItem" };

        private class Part { public string Slot, Prefab; public int Quality, Variant; }

        private static readonly List<Part>[] Sets = new List<Part>[Count];
        private static Player _loadedFor;

        // ---------- Speichern / Laden ----------

        private static void EnsureLoaded(Player p)
        {
            if (_loadedFor == p) return;
            _loadedFor = p;
            for (int i = 0; i < Count; i++)
            {
                Sets[i] = new List<Part>();
                if (!p.m_customData.TryGetValue(SaveKey + (i + 1), out var s) || string.IsNullOrEmpty(s)) continue;
                foreach (var line in s.Split('\n'))
                {
                    var f = line.Split('\t');
                    if (f.Length < 4 || !int.TryParse(f[2], out int q) || !int.TryParse(f[3], out int v)) continue;
                    Sets[i].Add(new Part { Slot = f[0], Prefab = f[1], Quality = q, Variant = v });
                }
            }
        }

        private static string PrefabOf(ItemDrop.ItemData it) => it?.m_dropPrefab != null ? it.m_dropPrefab.name : "";
        private static ItemDrop.ItemData Get(Player p, string field) => Util.GetField(p, field) as ItemDrop.ItemData;
        private static string Name(ItemDrop.ItemData it) =>
            Localization.instance != null ? Localization.instance.Localize(it.m_shared.m_name) : it.m_shared.m_name;

        private static string NameOf(string prefab)
        {
            var go = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(prefab) : null;
            var d = go != null ? go.GetComponent<ItemDrop>() : null;
            return d != null ? Name(d.m_itemData) : prefab;
        }

        private static IEnumerable<ItemDrop.ItemData> Accessories(Player p)
        {
            var inv = p.GetInventory();
            int b = ExtraSlots.BaseHeight(inv);
            if (!ExtraSlots.AccOn || b < 0) yield break;
            for (int i = 0; i < ExtraSlots.AccCount; i++)
            {
                var it = inv.GetItemAt(i, b + ExtraSlots.AccRow);
                if (it != null) yield return it;
            }
        }

        private static void Save(Player p, int index)
        {
            var parts = new List<Part>();
            void Add(string slot, ItemDrop.ItemData it)
            {
                if (it != null && PrefabOf(it).Length > 0)
                    parts.Add(new Part { Slot = slot, Prefab = PrefabOf(it), Quality = it.m_quality, Variant = it.m_variant });
            }

            foreach (var f in Worn) Add(f, Get(p, f));
            var right = Get(p, "m_rightItem");
            var left = Get(p, "m_leftItem");
            if (right == null && left == null) { right = Get(p, "m_hiddenRightItem"); left = Get(p, "m_hiddenLeftItem"); }   // weggesteckte Waffen
            Add("right", right);
            Add("left", left);
            Add("ammo", Get(p, "m_ammoItem"));
            if (ExtraSlots.BeltOn) Add("belt", BeltSlot.BeltInSlot(p));
            foreach (var it in Accessories(p)) Add("acc", it);

            if (parts.Count == 0)
            {
                p.Message(MessageHud.MessageType.Center, L.T("Du hast nichts angelegt", "You have nothing equipped"));
                return;
            }
            Sets[index] = parts;
            var sb = new StringBuilder();
            foreach (var a in parts)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(a.Slot).Append('\t').Append(a.Prefab).Append('\t').Append(a.Quality).Append('\t').Append(a.Variant);
            }
            p.m_customData[SaveKey + (index + 1)] = sb.ToString();
            p.Message(MessageHud.MessageType.Center, "Set " + (index + 1) + L.T(" gespeichert, Teile: ", " saved, pieces: ") + parts.Count);
        }

        // ---------- Anlegen ----------

        private static void Wear(Player p, int index)
        {
            var set = Sets[index];
            if (set.Count == 0)
            {
                p.Message(MessageHud.MessageType.Center, "Set " + (index + 1) + L.T(" ist leer. Speichern: ", " is empty. Save it with: ") + "Shift + " + ExtraSlots.Pretty(Keys[index].Value));
                return;
            }
            if (p.IsDead() || p.IsTeleporting() || p.InAttack() || p.InDodge()) return;

            var used = new HashSet<ItemDrop.ItemData>();
            var missing = new List<string>();
            var failed = new List<string>();

            ItemDrop.ItemData Find(Part a)
            {
                ItemDrop.ItemData best = null; int bestScore = -1;
                foreach (var it in p.GetInventory().GetAllItems())
                {
                    if (it?.m_shared == null || used.Contains(it) || PrefabOf(it) != a.Prefab) continue;
                    // genau dieses Teil, sonst (z.B. inzwischen aufgewertet) das beste davon; Angelegtes bevorzugen
                    int score = (it.m_quality == a.Quality ? 1000 : 0) + (it.m_variant == a.Variant ? 100 : 0) + it.m_quality * 2 + (it.m_equipped ? 1 : 0);
                    if (it.m_shared.m_useDurability && it.m_durability <= 0f) score -= 5000;
                    if (best == null || score > bestScore) { best = it; bestScore = score; }
                }
                if (best != null) used.Add(best);
                else if (a.Slot != "ammo") missing.Add(NameOf(a.Prefab));
                return best;
            }

            Part PartOf(string slot) => set.Find(a => a.Slot == slot);

            // Rüstung, Hilfsmittel, Schmuck: genau wie gespeichert
            foreach (var f in Worn)
            {
                var a = PartOf(f);
                var cur = Get(p, f);
                if (a == null)
                {
                    if (cur == null) continue;
                    // Volles Inventar: ausgezogene Rüstung hätte keinen Platz und würde gleich wieder angelegt
                    if (ExtraSlots.IsExtraRow(p.GetInventory(), cur.m_gridPos.y) && ExtraSlots.FindFreeNormal(p.GetInventory()).x < 0) failed.Add(Name(cur));
                    else p.UnequipItem(cur);
                    continue;
                }
                var want = Find(a);
                if (want == null || want == cur) continue;
                if (AccessorySlots.InSlot(want) || BeltSlot.BeltInSlot(p) == want) continue;   // wirkt schon im eigenen Slot (nochmal anlegen = ablegen)
                if (!p.EquipItem(want)) failed.Add(Name(want));
            }

            // Hände
            Part ra = PartOf("right"), la = PartOf("left");
            if (ra != null || la != null)
            {
                var right = ra != null ? Find(ra) : null;
                var left = la != null ? Find(la) : null;
                bool nothing = right == null && left == null;   // alles fehlt: Hände lassen, wie sie sind
                if (!nothing)
                {
                    if (right == null && ra == null && p.RightItem != null) p.UnequipItem(p.RightItem);
                    if (right != null && p.RightItem != right && !p.EquipItem(right)) failed.Add(Name(right));
                    if (p.LeftItem != null && p.LeftItem != left && (left != null || la == null)) p.UnequipItem(p.LeftItem);
                    if (left != null && p.LeftItem != left && !p.EquipItem(left)) failed.Add(Name(left));
                }
            }

            var ammo = PartOf("ammo");
            if (ammo != null)
            {
                var it = Find(ammo);
                if (it != null && Get(p, "m_ammoItem") != it) p.EquipItem(it);
            }

            var belt = PartOf("belt");
            if (belt != null)
            {
                var it = Find(belt);
                if (it != null && BeltSlot.BeltInSlot(p) != it) p.EquipItem(it);
            }

            WearAccessories(p, set.Where(a => a.Slot == "acc").Select(Find).Where(i => i != null).ToList());

            string msg = "Set " + (index + 1) + L.T(" angelegt", " equipped");
            if (missing.Count > 0) msg += "\n" + L.T("Nicht dabei: ", "Not with you: ") + string.Join(", ", missing);
            if (failed.Count > 0) msg += "\n" + L.T("Ging nicht: ", "Did not work: ") + string.Join(", ", failed);
            p.Message(MessageHud.MessageType.Center, msg);
        }

        /// <summary>Zubehör-Slots: nicht gewünschte gegen gewünschte tauschen (geht auch bei vollem Inventar).</summary>
        private static void WearAccessories(Player p, List<ItemDrop.ItemData> want)
        {
            if (want.Count == 0) return;
            if (!ExtraSlots.AccOn || ExtraSlots.BaseHeight(p.GetInventory()) < 0)
            {
                if (Get(p, "m_utilityItem") == null) p.EquipItem(want[0]);   // ohne Zubehör-Slots passt nur eins
                return;
            }
            var now = Accessories(p).ToList();
            var add = want.Where(i => !now.Contains(i)).ToList();
            var remove = now.Where(i => !want.Contains(i)).ToList();
            while (add.Count > 0 && remove.Count > 0)
            {
                var a = add[0]; var r = remove[0];
                add.RemoveAt(0); remove.RemoveAt(0);
                var pos = r.m_gridPos; r.m_gridPos = a.m_gridPos; a.m_gridPos = pos;
            }
            foreach (var r in remove) AccessorySlots.MoveOut(p, r);
            foreach (var a in add) AccessorySlots.MoveIntoSlot(p, a);
            Util.Call(p.GetInventory(), "Changed");
        }

        // ---------- Tasten ----------

        private static ConfigEntry<KeyboardShortcut>[] Keys => Cfg.SetKeys;

        private static readonly KeyCode[][] Mods =
        {
            new[] { KeyCode.LeftControl, KeyCode.RightControl },
            new[] { KeyCode.LeftAlt, KeyCode.RightAlt },
            new[] { KeyCode.LeftShift, KeyCode.RightShift },
        };

        /// <summary>Passen die gehaltenen Tasten Strg/Alt/Shift genau? (Laufen mit W usw. stört nicht)</summary>
        private static bool ModsMatch(KeyboardShortcut k, bool extraShift)
        {
            for (int i = 0; i < Mods.Length; i++)
            {
                bool want = k.Modifiers.Any(m => Mods[i].Contains(m)) || (i == 2 && extraShift);
                if (want != (Input.GetKey(Mods[i][0]) || Input.GetKey(Mods[i][1]))) return false;
            }
            return true;
        }

        /// <summary>Wird gerade eine Set-Taste gedrückt? Dann darf die Schnellleiste nicht auch reagieren.</summary>
        internal static bool KeyHeld()
        {
            if (!Cfg.SetsEnabled.Value) return false;
            foreach (var e in Keys)
            {
                var k = e.Value;
                if (k.MainKey != KeyCode.None && Input.GetKey(k.MainKey) && (ModsMatch(k, false) || ModsMatch(k, true))) return true;
            }
            return false;
        }

        private static bool _crouchPrev, _crouchBefore;

        internal static void HandleInput()
        {
            var p = Player.m_localPlayer;
            if (p == null) { _loadedFor = null; return; }
            if (!Cfg.SetsEnabled.Value) return;

            // Strg schaltet in Valheim auch das Schleichen um: Stand von vorher merken und nach dem Wechsel zurückstellen
            if (Input.GetKeyDown(KeyCode.LeftControl)) _crouchBefore = _crouchPrev;
            _crouchPrev = Util.GetField(p, "m_crouchToggled") is bool c && c;

            for (int i = 0; i < Count; i++)
            {
                var k = Keys[i].Value;
                if (k.MainKey == KeyCode.None || !Input.GetKeyDown(k.MainKey)) continue;
                bool wear = ModsMatch(k, false);
                if (!wear && !ModsMatch(k, true)) continue;
                if (Util.InputBlocked() || ShoppingList.Typing()) return;
                EnsureLoaded(p);
                if (wear) Wear(p, i); else Save(p, i);
                if (Input.GetKey(KeyCode.LeftControl))
                {
                    Util.SetField(p, "m_crouchToggled", _crouchBefore);
                    _crouchPrev = _crouchBefore;
                }
                return;
            }
        }

        /// <summary>Tooltip-Zeile: zu welchen Sets gehört das Item?</summary>
        internal static string Hint(ItemDrop.ItemData it)
        {
            var p = Player.m_localPlayer;
            if (p == null || it == null || !Cfg.SetsEnabled.Value) return "";
            EnsureLoaded(p);
            string prefab = PrefabOf(it), list = "";
            if (prefab.Length == 0) return "";
            for (int i = 0; i < Count; i++)
                if (Sets[i].Any(a => a.Slot != "ammo" && a.Prefab == prefab)) list += (list.Length > 0 ? ", " : "") + (i + 1);
            return list.Length == 0 ? "" : "\n<color=#8FC7FF>" + L.T("Ausrüstungs-Set: ", "Gear set: ") + list + "</color>";
        }
    }

    [HarmonyPatch(typeof(Player), "UseHotbarItem")]
    internal static class Player_UseHotbarItem_GearSets
    {
        private static bool Prefix() => !GearSets.KeyHeld();
    }

    [HarmonyPatch(typeof(ItemDrop.ItemData), "GetTooltip",
        new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(bool), typeof(float), typeof(int), typeof(bool) })]
    internal static class ItemData_GetTooltip_GearSets
    {
        private static void Postfix(object[] __args, ref string __result)
        {
            if (__args.Length < 6 || (__args[2] is bool crafting && crafting) || (__args[5] is bool appending && appending)) return;
            __result += GearSets.Hint(__args[0] as ItemDrop.ItemData);
        }
    }
}

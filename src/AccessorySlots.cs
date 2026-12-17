using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using HarmonyLib;
using UnityEngine;

namespace Pscht_QoL
{
    /// <summary>
    /// 3 Zubehör-Slots (Extra-Reihe 4, x = 0..2) für Ringe, Halsketten, Zauberbücher, Ohrringe usw. aus anderen Mods.
    /// Diese Items sind im Spiel normale Hilfsmittel (Utility) – Valheim erlaubt davon nur eins. Wie beim Gürtel werden
    /// sie deshalb nicht normal angelegt: Sie liegen im Slot, der Mod schaltet ihren Effekt (Statuseffekt) ein und
    /// markiert sie als "angelegt", damit andere Mods sie in GetEquippedItems finden. Die Markierung wird nicht gespeichert.
    /// </summary>
    internal static class AccessorySlots
    {
        // Erkennung für Rechtsklick (Prefab- oder Item-Name), z.B. RingSwamp_TW, $jc_necklace_red, BMP_Eitr_Earring, ArmorFirecallerTome_DO
        private static readonly Regex Pattern = new Regex("ring|neck|amulet|pendant|tome|book|earring|charm|talisman|bracelet|jewel|brooch",
                                                          RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Dictionary<int, StatusEffect> _active = new Dictionary<int, StatusEffect>();
        private static readonly HashSet<ItemDrop.ItemData> _flagged = new HashSet<ItemDrop.ItemData>();
        private static float _next;

        private static bool IsUtility(ItemDrop.ItemData item) =>
            item?.m_shared != null && item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Utility;

        /// <summary>Darf in einen Zubehör-Slot (reinziehen): jedes Hilfsmittel außer dem Gürtel (der hat seinen Slot).</summary>
        internal static bool Fits(ItemDrop.ItemData item) =>
            IsUtility(item) && !(ExtraSlots.BeltOn && ExtraSlots.IsBelt(item));

        /// <summary>Erkanntes Zubehör (Rechtsklick legt es in einen Zubehör-Slot).</summary>
        internal static bool IsAccessory(ItemDrop.ItemData item)
        {
            if (!Fits(item) || ExtraSlots.IsBelt(item)) return false;
            string prefab = item.m_dropPrefab != null ? item.m_dropPrefab.name : "";
            string name = item.m_shared.m_name ?? "";
            if (prefab.IndexOf("belt", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("belt", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return Pattern.IsMatch(prefab) || Pattern.IsMatch(name);
        }

        internal static bool Flagged(ItemDrop.ItemData item) => item != null && _flagged.Contains(item);
        private static readonly string[] GearFields = { "m_rightItem", "m_leftItem", "m_chestItem", "m_legItem", "m_helmetItem", "m_shoulderItem", "m_utilityItem", "m_trinketItem", "m_ammoItem" };

        /// <summary>Ist das Item im Spiel wirklich angelegt (Hand, Rüstung, Hilfsmittel …)? Humanoid.IsItemEquipped ist nicht öffentlich.</summary>
        internal static bool GearEquipped(Humanoid h, ItemDrop.ItemData item)
        {
            if (h == null || item == null) return false;
            foreach (var f in GearFields) if (ReferenceEquals(Util.GetField(h, f), item)) return true;
            return false;
        }


        private static int SlotOf(Inventory inv, ItemDrop.ItemData item)
        {
            int b = ExtraSlots.BaseHeight(inv);
            if (b < 0 || item == null || ExtraSlots.Loading || !Fits(item) || item.m_gridPos.y != b + ExtraSlots.AccRow || item.m_gridPos.x >= ExtraSlots.AccCount) return -1;
            return inv.ContainsItem(item) ? item.m_gridPos.x : -1;
        }

        /// <summary>Liegt das Item (des lokalen Spielers) in einem Zubehör-Slot?</summary>
        internal static bool InSlot(ItemDrop.ItemData item)
        {
            var p = Player.m_localPlayer;
            return p != null && SlotOf(p.GetInventory(), item) >= 0;
        }

        /// <summary>In den ersten freien Zubehör-Slot legen. false = alle belegt.</summary>
        internal static bool MoveIntoSlot(Player p, ItemDrop.ItemData item)
        {
            var inv = p.GetInventory();
            int b = ExtraSlots.BaseHeight(inv);
            if (b < 0 || !inv.ContainsItem(item)) return false;
            for (int i = 0; i < ExtraSlots.AccCount; i++)
            {
                if (inv.GetItemAt(i, b + ExtraSlots.AccRow) != null) continue;
                item.m_gridPos = new Vector2i(i, b + ExtraSlots.AccRow);
                Util.Call(inv, "Changed");
                return true;
            }
            return false;
        }

        /// <summary>Aus dem Zubehör-Slot zurück ins Inventar.</summary>
        internal static void MoveOut(Player p, ItemDrop.ItemData item)
        {
            var inv = p.GetInventory();
            var free = ExtraSlots.FindFreeNormal(inv);
            if (free.x < 0) return;
            item.m_gridPos = free;
            Unflag(p, item);
            Util.Call(inv, "Changed");
        }

        private static void Unflag(Player p, ItemDrop.ItemData item)
        {
            _flagged.Remove(item);
            if (p == null || !AccessorySlots.GearEquipped(p, item)) item.m_equipped = false;
        }

        internal static void Tick()
        {
            if (Time.time < _next) return;
            _next = Time.time + 0.3f;
            var p = Player.m_localPlayer;
            if (p == null) { _active.Clear(); _flagged.Clear(); return; }
            var inv = p.GetInventory();
            int b = ExtraSlots.BaseHeight(inv);
            var seman = p.GetSEMan();
            var want = new Dictionary<int, KeyValuePair<StatusEffect, int>>();

            if (ExtraSlots.AccOn && b >= 0)
            {
                // Zubehör noch normal als Hilfsmittel angelegt (alter Spielstand, Slots waren voll)? -> in einen freien Slot
                if (Util.GetField(p, "m_utilityItem") is ItemDrop.ItemData util && IsAccessory(util) && HasFree(inv, b))
                {
                    p.UnequipItem(util, false);
                    MoveIntoSlot(p, util);
                }

                for (int i = 0; i < ExtraSlots.AccCount; i++)
                {
                    var it = inv.GetItemAt(i, b + ExtraSlots.AccRow);
                    if (it == null || !Fits(it)) continue;
                    it.m_equipped = true;
                    _flagged.Add(it);
                    var se = it.m_shared.m_equipStatusEffect;
                    if (se != null) want[se.NameHash()] = new KeyValuePair<StatusEffect, int>(se, it.m_quality);
                }
            }

            // Was den Slot verlassen hat: Markierung weg
            if (_flagged.Count > 0)
                foreach (var it in new List<ItemDrop.ItemData>(_flagged))
                    if (!ExtraSlots.AccOn || SlotOf(inv, it) < 0) Unflag(p, it);

            // Effekte: nicht mehr gewollte aus (aber nicht, wenn normale Ausrüstung denselben Effekt gibt), fehlende an
            var equipSE = Util.GetField(p, "m_equipmentStatusEffects") as HashSet<StatusEffect>;
            foreach (var hash in new List<int>(_active.Keys))
            {
                if (want.ContainsKey(hash)) continue;
                bool fromGear = false;
                if (equipSE != null) foreach (var s in equipSE) if (s != null && s.NameHash() == hash) { fromGear = true; break; }
                if (!fromGear) seman.RemoveStatusEffect(hash, true);
                _active.Remove(hash);
            }
            foreach (var kv in want)
            {
                if (!seman.HaveStatusEffect(kv.Key)) seman.AddStatusEffect(kv.Value.Key, false, kv.Value.Value, 0f);
                _active[kv.Key] = kv.Value.Key;
            }
        }

        private static bool HasFree(Inventory inv, int b)
        {
            for (int i = 0; i < ExtraSlots.AccCount; i++) if (inv.GetItemAt(i, b + ExtraSlots.AccRow) == null) return true;
            return false;
        }

        /// <summary>Vor dem Speichern: "angelegt"-Markierung weg (sonst legt das Spiel beim Laden alles normal an).</summary>
        internal static void BeforeSave(Player p)
        {
            foreach (var it in _flagged) if (!GearEquipped(p, it)) it.m_equipped = false;
        }

        internal static void AfterSave()
        {
            foreach (var it in _flagged) it.m_equipped = true;
        }
    }

    /// <summary>Zubehör "anlegen" (Rechtsklick/Schnellleiste) = in einen Zubehör-Slot legen bzw. wieder heraus.</summary>
    [HarmonyPatch(typeof(Humanoid), "EquipItem")]
    internal static class Humanoid_EquipItem_Accessory
    {
        private static bool Prefix(Humanoid __instance, object[] __args, ref bool __result)
        {
            if (!ExtraSlots.AccOn || ExtraSlots.Loading || __args.Length == 0) return true;
            if (!(__instance is Player p) || p != Player.m_localPlayer) return true;
            if (!(__args[0] is ItemDrop.ItemData item)) return true;
            if (ExtraSlots.BaseHeight(p.GetInventory()) < 0) return true;

            if (AccessorySlots.InSlot(item))
            {
                AccessorySlots.MoveOut(p, item);   // schon im Slot -> ablegen
                __result = true;
                return false;
            }
            if (!AccessorySlots.IsAccessory(item) || !AccessorySlots.MoveIntoSlot(p, item)) return true;   // Slots voll: normal anlegen
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(Player), "Save")]
    internal static class Player_Save_Accessory
    {
        private static void Prefix(Player __instance) => AccessorySlots.BeforeSave(__instance);
        private static void Postfix() => AccessorySlots.AfterSave();
    }
}

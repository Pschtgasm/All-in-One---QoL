using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Pscht_QoL
{
    /// <summary>
    /// Aufheben-Filter: markierte Items werden nicht mehr automatisch aufgehoben (mit E geht es weiter).
    /// Taste (Standard U) auf ein Item im Inventar oder am Boden = markieren / wieder aufheben;
    /// ohne Item im Blick = Filter aus- und wieder einschalten. Liste liegt in der .local.txt (gilt für alle Charaktere).
    /// </summary>
    internal static class PickupFilter
    {
        /// <summary>true nur, solange Valheim gerade das automatische Aufheben berechnet.</summary>
        internal static bool InAutoPickup;

        private static HashSet<string> _prefabs;      // Prefab-Namen
        private static HashSet<string> _names;        // dazu die Item-Namen ($item_stone)
        private static ObjectDB _namesFor;
        private static int _namesCount;

        internal static bool Active => Cfg.PickupFilterEnabled.Value && Cfg.PickupFilterOn.Value;

        private static HashSet<string> Prefabs
        {
            get
            {
                if (_prefabs == null)
                {
                    _prefabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var s in (Cfg.PickupFilterItems.Value ?? "").Split(','))
                        if (s.Trim().Length > 0) _prefabs.Add(s.Trim());
                }
                return _prefabs;
            }
        }

        private static HashSet<string> Names
        {
            get
            {
                var db = ObjectDB.instance;
                int count = db != null ? db.m_items.Count : 0;
                if (_names != null && _namesFor == db && _namesCount == count) return _names;
                _names = new HashSet<string>();
                _namesFor = db; _namesCount = count;
                if (db == null || Prefabs.Count == 0) return _names;
                foreach (var go in db.m_items)
                {
                    if (go == null || !Prefabs.Contains(go.name)) continue;
                    var d = go.GetComponent<ItemDrop>();
                    if (d != null) _names.Add(d.m_itemData.m_shared.m_name);
                }
                return _names;
            }
        }

        internal static bool Blocked(ItemDrop.ItemData it) => it?.m_shared != null && Names.Contains(it.m_shared.m_name);
        internal static bool BlockedName(string name) => name != null && Names.Contains(name);

        internal static void HandleInput()
        {
            var p = Player.m_localPlayer;
            if (p == null || !Cfg.PickupFilterEnabled.Value || !Cfg.PickupFilterKey.Value.IsDown()) return;
            if (Util.InputBlocked() || ShoppingList.Typing()) return;

            if (InventoryGui.IsVisible())
            {
                var it = InventoryGui.instance != null ? ChestFeatures.HoveredItem(InventoryGui.instance, out _) : null;
                if (it != null) Toggle(p, it);
                return;
            }
            var hover = p.GetHoverObject();
            var drop = hover != null ? hover.GetComponentInParent<ItemDrop>() : null;
            if (drop != null && !drop.IsPiece()) { Toggle(p, drop.m_itemData); return; }

            Cfg.PickupFilterOn.Value = !Cfg.PickupFilterOn.Value;
            p.Message(MessageHud.MessageType.Center, Cfg.PickupFilterOn.Value
                ? L.T("Aufheben-Filter an, markierte Items: ", "Pickup filter on, marked items: ") + Names.Count
                : L.T("Aufheben-Filter aus: alles wird aufgehoben", "Pickup filter off: everything is picked up"));
        }

        private static void Toggle(Player p, ItemDrop.ItemData it)
        {
            string name = it.m_shared.m_name;
            string shown = Localization.instance != null ? Localization.instance.Localize(name) : name;
            var db = ObjectDB.instance;
            if (db == null) return;
            if (Blocked(it))
            {
                foreach (var go in db.m_items)
                {
                    var d = go != null && Prefabs.Contains(go.name) ? go.GetComponent<ItemDrop>() : null;
                    if (d != null && d.m_itemData.m_shared.m_name == name) Prefabs.Remove(go.name);
                }
                p.Message(MessageHud.MessageType.Center, L.T("Wird wieder aufgehoben: ", "Picked up again: ") + shown);
            }
            else
            {
                var go = it.m_dropPrefab != null ? it.m_dropPrefab
                    : db.m_items.Find(g => g != null && g.GetComponent<ItemDrop>() is ItemDrop d && d.m_itemData.m_shared.m_name == name);
                if (go == null) return;
                Prefabs.Add(Util.PrefabName(go));
                Cfg.PickupFilterOn.Value = true;   // wer markiert, will den Filter auch
                p.Message(MessageHud.MessageType.Center, L.T("Wird nicht mehr automatisch aufgehoben: ", "No longer picked up automatically: ") + shown);
            }
            Cfg.PickupFilterItems.Value = string.Join(",", Prefabs);
            _names = null;
        }

        internal static string Hint() => "\n<color=#FF9A60>" + L.T("Wird nicht automatisch aufgehoben", "Not picked up automatically") +
                                         "</color> [<color=yellow><b>" + Cfg.PickupFilterKey.Value + "</b></color>]";
    }

    [HarmonyPatch(typeof(Player), "AutoPickup")]
    internal static class Player_AutoPickup_Filter
    {
        private static void Prefix(Player __instance) => PickupFilter.InAutoPickup = __instance == Player.m_localPlayer && PickupFilter.Active;
        private static void Finalizer() => PickupFilter.InAutoPickup = false;
    }

    /// <summary>Valheim lässt beim automatischen Aufheben Items liegen, für die HaveUniqueKey(Name) gilt – hier hängen wir uns ein.</summary>
    [HarmonyPatch(typeof(Player), nameof(Player.HaveUniqueKey))]
    internal static class Player_HaveUniqueKey_PickupFilter
    {
        private static void Postfix(object[] __args, ref bool __result)
        {
            if (PickupFilter.InAutoPickup && !__result && PickupFilter.BlockedName(__args[0] as string)) __result = true;
        }
    }

    [HarmonyPatch(typeof(ItemDrop), nameof(ItemDrop.GetHoverText))]
    internal static class ItemDrop_GetHoverText_PickupFilter
    {
        private static void Postfix(ItemDrop __instance, ref string __result)
        {
            if (PickupFilter.Active && PickupFilter.Blocked(__instance.m_itemData) && !__instance.IsPiece()) __result += PickupFilter.Hint();
        }
    }

    [HarmonyPatch(typeof(ItemDrop.ItemData), "GetTooltip",
        new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(bool), typeof(float), typeof(int), typeof(bool) })]
    internal static class ItemData_GetTooltip_PickupFilter
    {
        private static void Postfix(object[] __args, ref string __result)
        {
            if (__args.Length < 6 || (__args[2] is bool crafting && crafting) || (__args[5] is bool appending && appending)) return;
            if (PickupFilter.Active && PickupFilter.Blocked(__args[0] as ItemDrop.ItemData)) __result += "\n" + PickupFilter.Hint();
        }
    }
}

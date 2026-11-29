using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Pscht_QoL
{
    /// <summary>
    /// 28 - Skill-Boni, Sammeln und Handwerk: Holzfällen, Angeln, Kochen, Landwirtschaft, Handwerk.
    /// </summary>
    internal static class SkillBonusGather
    {
        internal static bool WoodOn => Cfg.SkillBonusEnabled.Value && Cfg.BonusWood.Value;
        internal static bool FishOn => Cfg.SkillBonusEnabled.Value && Cfg.BonusFish.Value;
        internal static bool CookOn => Cfg.SkillBonusEnabled.Value && Cfg.BonusCook.Value;
        internal static bool FarmOn => Cfg.SkillBonusEnabled.Value && Cfg.BonusFarm.Value;
        internal static bool CraftOn => Cfg.SkillBonusEnabled.Value && Cfg.BonusCraft.Value;

        internal static float Lvl(Skills.SkillType t) => Player.m_localPlayer != null ? Player.m_localPlayer.GetSkillLevel(t) : 0f;

        /// <summary>Item ins Inventar legen, sonst vor dem Spieler fallen lassen.</summary>
        internal static void Give(Player p, GameObject prefab, int amount)
        {
            if (p == null || prefab == null || amount <= 0) return;
            if (p.GetInventory().CanAddItem(prefab, amount) && p.GetInventory().AddItem(prefab, amount)) return;
            var go = UnityEngine.Object.Instantiate(prefab, p.transform.position + p.transform.forward + Vector3.up, Quaternion.identity);
            go.GetComponent<ItemDrop>()?.SetStack(amount);
        }

        /// <summary>Holzfällen: am Baum/Stamm (beim Spieler, der schlägt) Skill eintragen, Schaden erhöhen, Ein-Schlag-Chance.</summary>
        internal static void OnTreeHit(HitData hit, bool tree)
        {
            if (!WoodOn || hit == null || hit.m_skill != Skills.SkillType.WoodCutting) return;
            var p = Player.m_localPlayer;
            if (p == null || hit.GetAttacker() != p) return;
            float lvl = p.GetSkillLevel(Skills.SkillType.WoodCutting);
            hit.m_skillLevel = lvl;   // für extra Holz beim Besitzer
            if (lvl >= 50f) hit.m_damage.m_chop *= 1.25f;
            if (tree && lvl >= 100f && UnityEngine.Random.value < 0.10f && hit.m_damage.m_chop > 0f)
            {
                hit.m_damage.m_chop = 100000f;
                p.Message(MessageHud.MessageType.TopLeft, L.T("Ein Schlag!", "One hit!"));
            }
        }

        // ---------- Kochen: Essen wirkt länger ----------
        internal static float FoodSlow(float lvl) => lvl >= 100f ? 1.20f : lvl >= 75f ? 1.10f : lvl >= 25f ? 1.05f : 1f;

        // ---------- Handwerk: Material zurück ----------
        internal static float RefundChance(float lvl) => lvl >= 100f ? 0.25f : lvl >= 75f ? 0.15f : lvl >= 50f ? 0.10f : lvl >= 25f ? 0.05f : 0f;
        internal static bool Crafting;

        internal static float HarvestChance(float lvl) => lvl >= 100f ? 0.5f : lvl >= 75f ? 0.25f : lvl >= 25f ? 0.10f : 0f;
    }

    // ===================== Holzfällen =====================

    [HarmonyPatch(typeof(TreeBase), nameof(TreeBase.Damage))]
    internal static class TreeBase_Damage_Bonus
    {
        private static void Prefix(HitData hit) { try { SkillBonusGather.OnTreeHit(hit, true); } catch (Exception e) { Plugin.LogWarn("Holzfällen: " + e.Message); } }
    }

    [HarmonyPatch(typeof(TreeLog), nameof(TreeLog.Damage))]
    internal static class TreeLog_Damage_Bonus
    {
        private static void Prefix(HitData hit) { try { SkillBonusGather.OnTreeHit(hit, false); } catch (Exception e) { Plugin.LogWarn("Holzfällen: " + e.Message); } }
    }

    /// <summary>Extra Holz: Treffer merken, während der Baum/Stamm seine Drops würfelt (beim Besitzer).</summary>
    [HarmonyPatch(typeof(TreeBase), "RPC_Damage")]
    internal static class TreeBase_RPCDamage_Wood
    {
        private static void Prefix(HitData hit) => SkillBonus.CurrentMineHit = hit;
        private static Exception Finalizer(Exception __exception) { SkillBonus.CurrentMineHit = null; return __exception; }
    }

    [HarmonyPatch(typeof(TreeLog), "RPC_Damage")]
    internal static class TreeLog_RPCDamage_Wood
    {
        private static void Prefix(HitData hit) => SkillBonus.CurrentMineHit = hit;
        private static Exception Finalizer(Exception __exception) { SkillBonus.CurrentMineHit = null; return __exception; }
    }

    /// <summary>Ab 75: umfallende Bäume und rollende Stämme verletzen den Spieler nicht.</summary>
    [HarmonyPatch(typeof(Character), "RPC_Damage")]
    internal static class Character_RPCDamage_Tree
    {
        private static void Prefix(Character __instance, object[] __args)
        {
            try
            {
                if (!SkillBonusGather.WoodOn || __instance != Player.m_localPlayer || __args.Length < 2 || !(__args[1] is HitData hit)) return;
                if (hit.m_hitType != HitData.HitType.Tree && hit.m_hitType != HitData.HitType.Impact) return;
                if (Player.m_localPlayer.GetSkillLevel(Skills.SkillType.WoodCutting) >= 75f) hit.ApplyModifier(0f);
            }
            catch (Exception e) { Plugin.LogWarn("Baum-Schutz: " + e.Message); }
        }
    }

    // ===================== Angeln =====================

    /// <summary>Ab 25 schneller einholen, ab 50 reißt die Schnur seltener (Werte gelten nur für diese eine Pose).</summary>
    [HarmonyPatch(typeof(FishingFloat), nameof(FishingFloat.Setup))]
    internal static class FishingFloat_Setup_Bonus
    {
        private static void Postfix(FishingFloat __instance, Character owner)
        {
            if (!SkillBonusGather.FishOn || owner == null || owner != Player.m_localPlayer) return;
            float lvl = SkillBonusGather.Lvl(Skills.SkillType.Fishing);
            if (lvl >= 25f) { __instance.m_pullLineSpeed *= 1.25f; __instance.m_pullLineSpeedMaxSkill *= 1.25f; }
            if (lvl >= 50f) __instance.m_breakDistance *= 1.5f;
        }
    }

    /// <summary>Ab 75 Chance auf zweiten Fisch, ab 100 Köder zurück.</summary>
    [HarmonyPatch(typeof(FishingFloat), nameof(FishingFloat.Catch))]
    internal static class FishingFloat_Catch_Bonus
    {
        private static readonly MethodInfo FindFloat = AccessTools.Method(typeof(FishingFloat), "FindFloat", new[] { typeof(Character) });

        private static void Prefix(Fish fish, Character owner, out string __state)
        {
            __state = null;
            try
            {
                if (!SkillBonusGather.FishOn || owner == null || owner != Player.m_localPlayer || fish == null) return;
                __state = Utils.GetPrefabName(fish.gameObject);   // vor dem Aufheben merken
                if (SkillBonusGather.Lvl(Skills.SkillType.Fishing) >= 100f && FindFloat != null && FindFloat.Invoke(null, new object[] { owner }) is FishingFloat ff)
                {
                    var bait = ZNetScene.instance?.GetPrefab(ff.GetBait());
                    if (bait != null) SkillBonusGather.Give(Player.m_localPlayer, bait, 1);
                }
            }
            catch (Exception e) { Plugin.LogWarn("Angeln: " + e.Message); }
        }

        private static void Postfix(Character owner, string __state)
        {
            try
            {
                if (__state == null || SkillBonusGather.Lvl(Skills.SkillType.Fishing) < 75f || UnityEngine.Random.value >= 0.20f) return;
                var prefab = ZNetScene.instance?.GetPrefab(__state);
                if (prefab == null) return;
                SkillBonusGather.Give(Player.m_localPlayer, prefab, 1);
                Player.m_localPlayer.Message(MessageHud.MessageType.TopLeft, L.T("Noch ein Fisch!", "Another fish!"));
            }
            catch (Exception e) { Plugin.LogWarn("Angeln: " + e.Message); }
        }
    }

    // ===================== Kochen =====================

    /// <summary>Essen wirkt länger: der Essens-Zähler läuft beim eigenen Spieler langsamer.</summary>
    [HarmonyPatch(typeof(Player), "UpdateFood")]
    internal static class Player_UpdateFood_Bonus
    {
        private static void Prefix(Player __instance, float dt, bool forceUpdate)
        {
            try
            {
                if (forceUpdate || !SkillBonusGather.CookOn || __instance != Player.m_localPlayer) return;
                float slow = SkillBonusGather.FoodSlow(__instance.GetSkillLevel(Skills.SkillType.Cooking));
                if (slow <= 1f) return;
                // Valheim zählt gleich dt * Rate dazu; vorher den Anteil abziehen, der "gespart" wird
                if (Util.GetField(__instance, "m_foodUpdateTimer") is float t)
                    Util.SetField(__instance, "m_foodUpdateTimer", t - dt * Game.m_foodRate * (1f - 1f / slow));
            }
            catch (Exception e) { Plugin.LogWarn("Essen-Bonus: " + e.Message); }
        }
    }

    /// <summary>Kochstation: beim Abnehmen fertigen Essens Chance auf eine Portion mehr (ab 50: 10 %, ab 100: 20 %).</summary>
    [HarmonyPatch(typeof(CookingStation), "OnInteract")]
    internal static class CookingStation_OnInteract_Bonus
    {
        private static void Prefix(CookingStation __instance, Humanoid user, out string __state)
        {
            __state = null;
            try
            {
                if (!SkillBonusGather.CookOn || user == null || user != Player.m_localPlayer || __instance.m_skill != Skills.SkillType.Cooking) return;
                float lvl = SkillBonusGather.Lvl(Skills.SkillType.Cooking);
                float chance = lvl >= 100f ? 0.20f : lvl >= 50f ? 0.10f : 0f;
                if (chance <= 0f || UnityEngine.Random.value >= chance) return;
                var zdo = __instance.GetComponent<ZNetView>()?.GetZDO();
                if (zdo == null || __instance.m_slots == null) return;
                string burnt = __instance.m_overCookedItem != null ? __instance.m_overCookedItem.name : "";
                for (int i = 0; i < __instance.m_slots.Length; i++)
                {
                    string name = zdo.GetString("slot" + i);
                    if (string.IsNullOrEmpty(name) || name == burnt) continue;
                    if (Util.Call(__instance, "IsItemDone", name) is bool done && done) { __state = name; return; }
                }
            }
            catch (Exception e) { Plugin.LogWarn("Koch-Bonus: " + e.Message); }
        }

        private static void Postfix(bool __result, string __state)
        {
            try
            {
                if (!__result || __state == null) return;
                var prefab = ZNetScene.instance?.GetPrefab(__state);
                if (prefab == null) return;
                SkillBonusGather.Give(Player.m_localPlayer, prefab, 1);
                Player.m_localPlayer.Message(MessageHud.MessageType.TopLeft, L.T("Eine Portion mehr!", "An extra portion!"));
            }
            catch (Exception e) { Plugin.LogWarn("Koch-Bonus: " + e.Message); }
        }
    }

    // ===================== Landwirtschaft =====================

    /// <summary>Extra Ernte bei allem, was Landwirtschaft hebt (Felder, Beeren usw.).</summary>
    [HarmonyPatch(typeof(Pickable), nameof(Pickable.Interact))]
    internal static class Pickable_Interact_Farm
    {
        private static int _lastId;
        private static float _lastTime;

        private static void Prefix(Pickable __instance, Humanoid character, out bool __state)
        {
            __state = false;
            try
            {
                if (!SkillBonusGather.FarmOn || character == null || character != Player.m_localPlayer) return;
                if (__instance.m_pickRaiseSkill != Skills.SkillType.Farming || __instance.m_itemPrefab == null) return;
                if (Util.GetField(__instance, "m_picked") is bool picked && picked) return;
                if (Util.GetField(__instance, "m_enabled") is int en && en == 0) return;
                int id = __instance.GetInstanceID();
                if (id == _lastId && Time.time - _lastTime < 3f) return;   // mehrfaches Klicken zählt nur einmal
                _lastId = id; _lastTime = Time.time;
                float chance = SkillBonusGather.HarvestChance(SkillBonusGather.Lvl(Skills.SkillType.Farming));
                __state = chance > 0f && UnityEngine.Random.value < chance;
            }
            catch (Exception e) { Plugin.LogWarn("Ernte-Bonus: " + e.Message); }
        }

        private static void Postfix(Pickable __instance, bool __state)
        {
            try
            {
                if (!__state) return;
                Util.Call(__instance, "Drop", __instance.m_itemPrefab, 1, 1);
                var name = __instance.m_itemPrefab.GetComponent<ItemDrop>()?.m_itemData?.m_shared?.m_name;
                Player.m_localPlayer?.Message(MessageHud.MessageType.TopLeft, L.T("Extra Ernte: ", "Extra harvest: ") + (name != null ? Localization.instance.Localize(name) : __instance.m_itemPrefab.name));
            }
            catch (Exception e) { Plugin.LogWarn("Ernte-Bonus: " + e.Message); }
        }
    }

    /// <summary>Ab 50 kostet Pflanzen mit dem Kultivator die Hälfte Ausdauer.</summary>
    [HarmonyPatch(typeof(Player), "GetBuildStamina")]
    internal static class Player_GetBuildStamina_Farm
    {
        private static void Postfix(Player __instance, ref float __result)
        {
            try
            {
                if (!SkillBonusGather.FarmOn || __instance != Player.m_localPlayer || __result <= 0f) return;
                var table = Util.GetField(__instance, "m_buildPieces") as PieceTable;
                if (table == null || table.m_skill != Skills.SkillType.Farming) return;
                if (__instance.GetSkillLevel(Skills.SkillType.Farming) >= 50f) __result *= 0.5f;
            }
            catch (Exception e) { Plugin.LogWarn("Kultivator-Bonus: " + e.Message); }
        }
    }

    // ===================== Handwerk =====================

    [HarmonyPatch(typeof(InventoryGui), "DoCrafting")]
    internal static class InventoryGui_DoCrafting_Refund
    {
        private static void Prefix() => SkillBonusGather.Crafting = true;
        private static Exception Finalizer(Exception __exception) { SkillBonusGather.Crafting = false; return __exception; }
    }

    /// <summary>Beim Herstellen: jede Zutat mit etwas Glück zurück.</summary>
    [HarmonyPatch(typeof(Player), nameof(Player.ConsumeResources))]
    internal static class Player_ConsumeResources_Refund
    {
        private static void Postfix(Player __instance, Piece.Requirement[] requirements, int qualityLevel, int multiplier)
        {
            try
            {
                if (!SkillBonusGather.Crafting || !SkillBonusGather.CraftOn || __instance != Player.m_localPlayer || requirements == null) return;
                float chance = SkillBonusGather.RefundChance(__instance.GetSkillLevel(Skills.SkillType.Crafting));
                if (chance <= 0f) return;
                var back = new List<string>();
                foreach (var req in requirements)
                {
                    if (req?.m_resItem == null) continue;
                    int amount = req.GetAmount(qualityLevel) * Math.Max(1, multiplier);
                    if (amount <= 0 || UnityEngine.Random.value >= chance) continue;
                    SkillBonusGather.Give(__instance, req.m_resItem.gameObject, amount);
                    back.Add(amount + "x " + Localization.instance.Localize(req.m_resItem.m_itemData.m_shared.m_name));
                }
                if (back.Count > 0) __instance.Message(MessageHud.MessageType.TopLeft, L.T("Material zurück: ", "Material back: ") + string.Join(", ", back));
            }
            catch (Exception e) { Plugin.LogWarn("Handwerk-Bonus: " + e.Message); }
        }
    }
}

namespace Pscht_QoL
{
    /// <summary>Kochen: im Tooltip von Essen die längere Dauer durch den Kochen-Bonus zeigen.</summary>
    [HarmonyLib.HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetTooltip),
        new System.Type[] { typeof(ItemDrop.ItemData), typeof(int), typeof(bool), typeof(float), typeof(int), typeof(bool) })]
    internal static class ItemData_GetTooltip_Food
    {
        private static void Postfix(ItemDrop.ItemData item, ref string __result)
        {
            try
            {
                if (!SkillBonusGather.CookOn || item?.m_shared == null || item.m_shared.m_foodBurnTime <= 0f) return;
                if (item.m_shared.m_food <= 0f && item.m_shared.m_foodStamina <= 0f && item.m_shared.m_foodEitr <= 0f) return;
                float lvl = SkillBonusGather.Lvl(Skills.SkillType.Cooking);
                float slow = SkillBonusGather.FoodSlow(lvl);
                if (slow <= 1f) return;
                int secs = UnityEngine.Mathf.RoundToInt(item.m_shared.m_foodBurnTime * slow);
                string dur = secs >= 60 ? (secs / 60) + "m " + (secs % 60) + "s" : secs + "s";
                int pct = UnityEngine.Mathf.RoundToInt((slow - 1f) * 100f);
                __result += "\n" + L.T("Mit Kochen-Bonus (+", "With cooking bonus (+") + pct + " %): <color=orange>" + dur + "</color>";
            }
            catch (System.Exception e) { Plugin.LogWarn("Essen-Tooltip: " + e.Message); }
        }
    }
}

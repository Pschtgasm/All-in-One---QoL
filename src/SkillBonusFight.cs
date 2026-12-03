using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Pscht_QoL
{
    /// <summary>
    /// 28 - Skill-Boni, Kampf: Blocken, Bögen, Armbrüste, Nahkampf-Waffen (je Waffenart), Elementar- und Blutmagie.
    /// </summary>
    internal static class SkillBonusFight
    {
        internal static bool BlockOn => Cfg.SkillBonusEnabled.Value && Cfg.BonusBlock.Value;
        internal static bool BowOn => Cfg.SkillBonusEnabled.Value && Cfg.BonusBow.Value;
        internal static bool CrossbowOn => Cfg.SkillBonusEnabled.Value && Cfg.BonusCrossbow.Value;

        /// <summary>Nahkampf-Waffe oder Magie mit eigenem Schalter, der an ist.</summary>
        internal static bool WeaponOn(Skills.SkillType t) =>
            Cfg.SkillBonusEnabled.Value && Cfg.BonusWeapon.TryGetValue(t, out var e) && e.Value;

        internal static bool IsMagic(Skills.SkillType t) => t == Skills.SkillType.ElementalMagic || t == Skills.SkillType.BloodMagic;

        internal const float ParryWindow = 0.4f;       // Vanilla 0.25
        internal static float LastParry = -100f;

        // ---------- Kritische Treffer: Schadenszahl dick und rot ----------
        private static readonly List<KeyValuePair<Vector3, float>> _crits = new List<KeyValuePair<Vector3, float>>();

        /// <summary>Treffpunkt merken; die Schadenszahl kommt dort (auch über den Server) etwas später an.</summary>
        internal static void MarkCrit(Vector3 point)
        {
            _crits.RemoveAll(k => Time.time - k.Value > 2f);
            _crits.Add(new KeyValuePair<Vector3, float>(point, Time.time));
        }

        /// <summary>Gehört diese Schadenszahl zu einem kritischen Treffer? (Treffer wird dabei verbraucht.)</summary>
        internal static bool TakeCrit(Vector3 pos)
        {
            for (int i = 0; i < _crits.Count; i++)
            {
                if (Time.time - _crits[i].Value > 2f || (_crits[i].Key - pos).sqrMagnitude > 0.01f) continue;
                _crits.RemoveAt(i);
                return true;
            }
            return false;
        }

        internal static Skills.SkillType WeaponSkill(Player p)
        {
            var w = p?.GetCurrentWeapon();
            return w?.m_shared != null ? w.m_shared.m_skillType : Skills.SkillType.None;
        }
    }

    // ===================== Ausdauer bei Angriffen =====================

    /// <summary>Nahkampf: Angriffe kosten weniger Ausdauer. Bögen ab 100: Spannen kostet nichts.</summary>
    [HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifyAttackStaminaUsage))]
    internal static class SEMan_AttackStamina_Bonus
    {
        private static void Postfix(SEMan __instance, ref float staminaUse)
        {
            try
            {
                if (!Cfg.SkillBonusEnabled.Value || staminaUse <= 0f) return;
                var p = SkillBonusMove.LocalOf(__instance);
                if (p == null) return;
                var t = SkillBonusFight.WeaponSkill(p);
                float lvl = p.GetSkillLevel(t);
                if (t == Skills.SkillType.Bows)
                {
                    if (SkillBonusFight.BowOn && lvl >= 100f) staminaUse = 0f;
                    return;
                }
                if (SkillBonusFight.IsMagic(t) || !SkillBonusFight.WeaponOn(t)) return;
                if (lvl >= 75f) staminaUse *= 0.85f;
                else if (lvl >= 25f) staminaUse *= 0.95f;
            }
            catch (Exception e) { Plugin.LogWarn("Angriffs-Ausdauer: " + e.Message); }
        }
    }

    // ===================== Schaden (beim Angreifer) =====================

    /// <summary>Kritische Treffer (Nahkampf), mehr Schaden mit Pfeilen/Bolzen, Schaden nach dem Parieren.</summary>
    [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
    internal static class Character_Damage_Fight
    {
        private static void Prefix(Character __instance, HitData hit)
        {
            try
            {
                if (!Cfg.SkillBonusEnabled.Value || hit == null) return;
                var p = Player.m_localPlayer;
                if (p == null || __instance == p || hit.GetAttacker() != p) return;
                var t = hit.m_skill;
                float lvl = p.GetSkillLevel(t);
                float mult = 1f;
                if (t == Skills.SkillType.Bows && SkillBonusFight.BowOn && lvl >= 75f) mult *= 1.15f;
                else if (t == Skills.SkillType.Crossbows && SkillBonusFight.CrossbowOn && lvl >= 100f) mult *= 1.15f;
                else if (!SkillBonusFight.IsMagic(t) && SkillBonusFight.WeaponOn(t))
                {
                    float crit = lvl >= 100f ? 0.10f : lvl >= 50f ? 0.05f : 0f;
                    if (crit > 0f && UnityEngine.Random.value < crit)
                    {
                        mult *= 2f;
                        SkillBonusFight.MarkCrit(hit.m_point);
                        p.Message(MessageHud.MessageType.TopLeft, L.T("Kritischer Treffer!", "Critical hit!"));
                    }
                }
                if (SkillBonusFight.BlockOn && Time.time - SkillBonusFight.LastParry < 5f && p.GetSkillLevel(Skills.SkillType.Blocking) >= 100f)
                    mult *= 1.2f;
                if (mult != 1f) hit.m_damage.Modify(mult);
            }
            catch (Exception e) { Plugin.LogWarn("Kampf-Bonus: " + e.Message); }
        }
    }

    // ===================== Blocken =====================

    [HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifyBlockStaminaUsage))]
    internal static class SEMan_BlockStamina_Bonus
    {
        private static void Postfix(SEMan __instance, ref float staminaUse)
        {
            if (!SkillBonusFight.BlockOn || staminaUse <= 0f) return;
            var p = SkillBonusMove.LocalOf(__instance);
            if (p == null) return;
            float lvl = p.GetSkillLevel(Skills.SkillType.Blocking);
            if (lvl >= 75f) staminaUse *= 0.75f;
            else if (lvl >= 25f) staminaUse *= 0.90f;
        }
    }

    /// <summary>Ab 50: größeres Parier-Fenster. Valheim prüft fest "Schild seit weniger als 0,25 s oben";
    /// liegt der Zeitpunkt zwischen 0,25 und 0,4 s, wird der Zähler für diesen einen Block kurz zurückgestellt.</summary>
    [HarmonyPatch(typeof(Humanoid), "BlockAttack")]
    internal static class Humanoid_BlockAttack_Parry
    {
        private static void Prefix(Humanoid __instance, out float __state)
        {
            __state = -2f;
            try
            {
                if (!SkillBonusFight.BlockOn || __instance != Player.m_localPlayer) return;
                if (!(Util.GetField(__instance, "m_blockTimer") is float timer) || timer < 0f) return;
                float lvl = Player.m_localPlayer.GetSkillLevel(Skills.SkillType.Blocking);
                if (timer < 0.25f) { __state = -1f; return; }   // normales Parieren: nur merken
                if (lvl >= 50f && timer < SkillBonusFight.ParryWindow)
                {
                    __state = timer;
                    Util.SetField(__instance, "m_blockTimer", 0.2f);
                }
            }
            catch (Exception e) { Plugin.LogWarn("Parieren: " + e.Message); }
        }

        private static void Postfix(Humanoid __instance, bool __result, float __state)
        {
            try
            {
                if (__state == -2f) return;
                if (__state >= 0f) Util.SetField(__instance, "m_blockTimer", __state);
                if (__result) SkillBonusFight.LastParry = Time.time;
            }
            catch (Exception e) { Plugin.LogWarn("Parieren: " + e.Message); }
        }
    }

    // ===================== Bögen und Armbrüste =====================

    /// <summary>Bögen ab 25: 10 % schneller spannen.</summary>
    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.GetAttackDrawPercentage))]
    internal static class Humanoid_DrawPercentage_Bow
    {
        private static void Postfix(Humanoid __instance, ref float __result)
        {
            if (!SkillBonusFight.BowOn || __result <= 0f || __result >= 1f || __instance != Player.m_localPlayer) return;
            if (SkillBonusFight.WeaponSkill(Player.m_localPlayer) != Skills.SkillType.Bows) return;
            if (Player.m_localPlayer.GetSkillLevel(Skills.SkillType.Bows) >= 25f) __result = Mathf.Clamp01(__result * 1.1f);
        }
    }

    /// <summary>Armbrüste: schneller nachladen (ab 25: 10 %, ab 75: 20 %).</summary>
    [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetWeaponLoadingTime))]
    internal static class ItemData_LoadingTime_Crossbow
    {
        private static void Postfix(ItemDrop.ItemData __instance, ref float __result)
        {
            if (!SkillBonusFight.CrossbowOn || __instance?.m_shared == null || __instance.m_shared.m_skillType != Skills.SkillType.Crossbows) return;
            float lvl = SkillBonusGather.Lvl(Skills.SkillType.Crossbows);
            if (lvl >= 75f) __result *= 0.8f;
            else if (lvl >= 25f) __result *= 0.9f;
        }
    }

    /// <summary>Ab 50: 20 % Chance, dass Pfeil oder Bolzen nicht verbraucht wird.</summary>
    [HarmonyPatch(typeof(Attack), "UseAmmo")]
    internal static class Attack_UseAmmo_Save
    {
        private static bool Prefix(Attack __instance, ref ItemDrop.ItemData ammoItem, ref bool __result)
        {
            try
            {
                var p = Player.m_localPlayer;
                if (p == null || !(Util.GetField(__instance, "m_character") is Humanoid h) || h != p) return true;
                var weapon = Util.GetField(__instance, "m_weapon") as ItemDrop.ItemData;
                if (weapon?.m_shared == null || string.IsNullOrWhiteSpace(weapon.m_shared.m_ammoType)) return true;
                var t = weapon.m_shared.m_skillType;
                bool on = (t == Skills.SkillType.Bows && SkillBonusFight.BowOn) || (t == Skills.SkillType.Crossbows && SkillBonusFight.CrossbowOn);
                if (!on || p.GetSkillLevel(t) < 50f || UnityEngine.Random.value >= 0.20f) return true;

                // wie Valheim die Munition sucht, nur ohne sie zu entfernen
                var ammo = p.GetAmmoItem();
                if (ammo != null && (!p.GetInventory().ContainsItem(ammo) || ammo.m_shared.m_ammoType != weapon.m_shared.m_ammoType)) ammo = null;
                if (ammo == null) ammo = p.GetInventory().GetAmmoItem(weapon.m_shared.m_ammoType);
                if (ammo == null || ammo.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Consumable) return true;
                ammoItem = ammo;
                Util.SetField(__instance, "m_ammoItem", ammo);
                __result = true;
                return false;
            }
            catch (Exception e) { Plugin.LogWarn("Munition sparen: " + e.Message); return true; }
        }
    }

    // ===================== Magie =====================

    /// <summary>Zauber kosten weniger Eitr (ab 25: 5 %, ab 75: 15 %).</summary>
    [HarmonyPatch(typeof(Attack), nameof(Attack.GetAttackEitr), new[] { typeof(Character), typeof(ItemDrop.ItemData) })]
    internal static class Attack_GetAttackEitr_Magic
    {
        private static void Postfix(Character character, ItemDrop.ItemData weapon, ref float __result)
        {
            if (__result <= 0f || character == null || character != Player.m_localPlayer || weapon?.m_shared == null) return;
            var t = weapon.m_shared.m_skillType;
            if (!SkillBonusFight.IsMagic(t) || !SkillBonusFight.WeaponOn(t)) return;
            float lvl = Player.m_localPlayer.GetSkillLevel(t);
            if (lvl >= 75f) __result *= 0.85f;
            else if (lvl >= 25f) __result *= 0.95f;
        }
    }

    /// <summary>Eitr erholt sich schneller (ab 50: 10 %, ab 100: 25 %); zählt die bessere der beiden Magien.</summary>
    [HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifyEitrRegen))]
    internal static class SEMan_EitrRegen_Magic
    {
        private static void Postfix(SEMan __instance, ref float eitrMultiplier)
        {
            var p = SkillBonusMove.LocalOf(__instance);
            if (p == null) return;
            float best = 1f;
            foreach (var t in new[] { Skills.SkillType.ElementalMagic, Skills.SkillType.BloodMagic })
            {
                if (!SkillBonusFight.WeaponOn(t)) continue;
                float lvl = p.GetSkillLevel(t);
                float m = lvl >= 100f ? 1.25f : lvl >= 50f ? 1.10f : 1f;
                if (m > best) best = m;
            }
            eitrMultiplier *= best;
        }
    }

    /// <summary>Kritischer Treffer: Schadenszahl dick, rot, größer und länger sichtbar.</summary>
    [HarmonyPatch(typeof(DamageText), "AddInworldText")]
    internal static class DamageText_AddInworldText_Crit
    {
        private static void Postfix(DamageText __instance, DamageText.TextType type, Vector3 pos, string text)
        {
            try
            {
                if (type > DamageText.TextType.Immune || text == "0" || !SkillBonusFight.TakeCrit(pos)) return;
                var list = Util.GetField(__instance, "m_worldTexts") as System.Collections.IList;
                if (list == null || list.Count == 0) return;
                var inst = list[list.Count - 1];
                if (!(Util.GetField(inst, "m_textField") is TMPro.TMP_Text tf)) return;
                tf.color = new Color(1f, 0.1f, 0.1f, 1f);
                tf.fontStyle |= TMPro.FontStyles.Bold;
                tf.fontSize *= 1.6f;
                tf.text += "!";
                Util.SetField(inst, "m_duration", 2.5f);
            }
            catch (Exception e) { Plugin.LogWarn("Krit-Zahl: " + e.Message); }
        }
    }
}

using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Pscht_QoL
{
    /// <summary>
    /// 28 - Skill-Boni: Extras bei festen Skill-Stufen (25/50/75/100). Jeder Skill einzeln abschaltbar.
    /// Springen: weniger Fallschaden, Doppelsprung. Spitzhacken: extra Erz, Explosion.
    /// </summary>
    internal static class SkillBonus
    {
        // ---------- Springen ----------
        internal static bool JumpOn => Cfg.SkillBonusEnabled.Value && Cfg.BonusJump.Value;
        internal static bool DoubleJumpUsed;

        // ---------- Spitzhacken ----------
        internal static bool PickOn => Cfg.SkillBonusEnabled.Value && Cfg.BonusPickaxe.Value;

        /// <summary>Chance auf extra Erz je Drop (1 = doppelt).</summary>
        internal static float ExtraOreChance(float lvl) => lvl >= 100f ? 1f : lvl >= 75f ? 0.25f : lvl >= 25f ? 0.10f : 0f;
        internal static float ExplosionChance(float lvl) => lvl >= 100f ? 0.10f : lvl >= 50f ? 0.05f : 0f;
        internal static float ExplosionRadius(float lvl) => lvl >= 75f ? 5f : 3f;

        internal static void HandleInput()
        {
            var p = Player.m_localPlayer;
            if (p == null || Util.InputBlocked() || !PickOn || !Cfg.BonusExplosionKey.Value.IsDown()) return;
            bool on = !Cfg.BonusExplosionOn.Value;
            Cfg.BonusExplosionOn.Value = on;
            p.Message(MessageHud.MessageType.Center, on ? L.T("Abbau-Explosion: an", "Mining explosion: on") : L.T("Abbau-Explosion: aus", "Mining explosion: off"));
        }

        /// <summary>Beim Abbauen gerade bearbeiteter Treffer (für extra Erz in DropTable.GetDropList).</summary>
        [ThreadStatic] internal static HitData CurrentMineHit;
    }

    // ===================== Springen =====================

    /// <summary>Doppelsprung: in der Luft nochmal springen (ab Skill 50).</summary>
    [HarmonyPatch(typeof(Character), nameof(Character.Jump))]
    internal static class Character_Jump_Double
    {
        private static bool Prefix(Character __instance)
        {
            try
            {
                if (!SkillBonus.JumpOn || !(__instance is Player p) || p != Player.m_localPlayer) return true;
                if (p.IsOnGround()) { SkillBonus.DoubleJumpUsed = false; return true; }
                if (SkillBonus.DoubleJumpUsed || p.IsDead() || p.IsEncumbered() || p.InDodge() || p.IsKnockedBack() || p.IsStaggering()
                    || p.IsAttached() || p.IsSwimming() || p.InWater() || p.IsDebugFlying() || p.InAttack()) return true;
                float lvl = p.GetSkillLevel(Skills.SkillType.Jump);
                if (lvl < 50f) return true;
                bool free = lvl >= 100f;
                if (!free && !p.HaveStamina(p.m_jumpStaminaUsage))
                {
                    Hud.instance?.StaminaBarEmptyFlash();
                    return true;
                }
                SkillBonus.DoubleJumpUsed = true;
                var body = p.GetComponent<Rigidbody>();
                Vector3 v = body != null ? body.linearVelocity : Vector3.zero;
                float up = p.m_jumpForce * (1f + p.GetSkillFactor(Skills.SkillType.Jump) * 0.4f);
                v.y = Mathf.Max(v.y, 0f) + up * 0.85f;
                float stamina = p.m_jumpStaminaUsage;
                if (free) p.m_jumpStaminaUsage = 0f;
                try { p.ForceJump(v); }
                finally { p.m_jumpStaminaUsage = stamina; }
                p.RaiseSkill(Skills.SkillType.Jump);
                return false;
            }
            catch (Exception e) { Plugin.LogWarn("Doppelsprung: " + e.Message); return true; }
        }
    }

    /// <summary>Doppelsprung zurücksetzen, sobald der Spieler wieder Boden hat.</summary>
    [HarmonyPatch(typeof(Character), "UpdateGroundContact")]
    internal static class Character_UpdateGroundContact_Double
    {
        private static void Postfix(Character __instance)
        {
            if (SkillBonus.DoubleJumpUsed && __instance == Player.m_localPlayer && __instance.IsOnGround()) SkillBonus.DoubleJumpUsed = false;
        }
    }

    /// <summary>Weniger Fallschaden (ab 25: -10 %, ab 75: erst 4 m höher).</summary>
    [HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifyFallDamage))]
    internal static class SEMan_ModifyFallDamage_Bonus
    {
        private static void Postfix(SEMan __instance, float baseDamage, ref float damage)
        {
            try
            {
                if (!SkillBonus.JumpOn || damage <= 0f || baseDamage <= 0f) return;
                var p = Util.GetField(__instance, "m_character") as Player;
                if (p == null || p != Player.m_localPlayer) return;
                float lvl = p.GetSkillLevel(Skills.SkillType.Jump);
                if (lvl < 25f) return;
                float f = 0.9f;
                if (lvl >= 75f)
                {
                    // Vanilla: Schaden = (Höhe - 4) / 16 * 100 → Höhe zurückrechnen, 4 m abziehen
                    float over = baseDamage / 100f * 16f;
                    float newBase = Mathf.Clamp01((over - 4f) / 16f) * 100f;
                    f *= newBase / baseDamage;
                }
                damage *= f;
            }
            catch (Exception e) { Plugin.LogWarn("Fallschaden-Bonus: " + e.Message); }
        }
    }

    // ===================== Spitzhacken =====================

    /// <summary>Explosion: ein Schlag sprengt ein Stück vom Vorkommen weg (ab 50). Läuft beim Spieler, der schlägt.</summary>
    [HarmonyPatch(typeof(MineRock5), nameof(MineRock5.Damage))]
    internal static class MineRock5_Damage_Explosion
    {
        private static void Postfix(MineRock5 __instance, HitData hit)
        {
            try
            {
                if (!SkillBonus.PickOn || !Cfg.BonusExplosionOn.Value || hit == null || hit.m_radius > 0f) return;
                if (hit.m_skill != Skills.SkillType.Pickaxes || hit.GetAttacker() != Player.m_localPlayer || hit.m_damage.m_pickaxe <= 0f) return;
                if (__instance == null || !__instance) return;
                var p = Player.m_localPlayer;
                float lvl = p.GetSkillLevel(Skills.SkillType.Pickaxes);
                float chance = SkillBonus.ExplosionChance(lvl);
                if (chance <= 0f || UnityEngine.Random.value >= chance) return;
                var boom = hit.Clone();
                boom.m_hitCollider = null;
                boom.m_radius = SkillBonus.ExplosionRadius(lvl);
                boom.m_damage.m_pickaxe = 10000f;
                boom.m_pushForce = 0f;
                __instance.Damage(boom);
                p.Message(MessageHud.MessageType.TopLeft, L.T("Explosion!", "Explosion!"));
                Plugin.LogInfo("Spitzhacken-Bonus: Explosion " + boom.m_radius + " m");
            }
            catch (Exception e) { Plugin.LogWarn("Abbau-Explosion: " + e.Message); }
        }
    }

    /// <summary>Extra Erz: während ein Bereich zerstört wird, den Treffer merken (läuft beim Besitzer des Vorkommens).</summary>
    [HarmonyPatch(typeof(MineRock5), "DamageArea")]
    internal static class MineRock5_DamageArea_Ore
    {
        private static void Prefix(HitData hit) => SkillBonus.CurrentMineHit = hit;
        private static Exception Finalizer(Exception __exception) { SkillBonus.CurrentMineHit = null; return __exception; }
    }

    [HarmonyPatch(typeof(MineRock), "RPC_Hit")]
    internal static class MineRock_RPCHit_Ore
    {
        private static void Prefix(HitData hit) => SkillBonus.CurrentMineHit = hit;
        private static Exception Finalizer(Exception __exception) { SkillBonus.CurrentMineHit = null; return __exception; }
    }

    [HarmonyPatch(typeof(DropTable), nameof(DropTable.GetDropList), new Type[0])]
    internal static class DropTable_GetDropList_Ore
    {
        private static void Postfix(ref List<GameObject> __result)
        {
            try
            {
                var hit = SkillBonus.CurrentMineHit;
                if (hit == null || __result == null || __result.Count == 0) return;
                float chance = 0f;
                if (hit.m_skill == Skills.SkillType.Pickaxes && SkillBonus.PickOn) chance = SkillBonus.ExtraOreChance(hit.m_skillLevel);
                else if (hit.m_skill == Skills.SkillType.WoodCutting && SkillBonusGather.WoodOn) chance = hit.m_skillLevel >= 25f ? 0.10f : 0f;   // m_skillLevel = Holzfällen (beim Schlagen gesetzt)
                if (chance <= 0f) return;
                int n = __result.Count;
                for (int i = 0; i < n; i++)
                    if (chance >= 1f || UnityEngine.Random.value < chance) __result.Add(__result[i]);
            }
            catch (Exception e) { Plugin.LogWarn("Extra-Erz: " + e.Message); }
        }
    }
}

using System;
using HarmonyLib;
using UnityEngine;

namespace Pscht_QoL
{
    /// <summary>
    /// 28 - Skill-Boni, Bewegung: Laufen, Schwimmen, Schleichen, Reiten.
    /// Die meisten Boni hängen an den Status-Effekt-Haken von SEMan (dort rechnet Valheim Tempo und Ausdauer um).
    /// </summary>
    internal static class SkillBonusMove
    {
        internal static bool RunOn => Cfg.SkillBonusEnabled.Value && Cfg.BonusRun.Value;
        internal static bool SwimOn => Cfg.SkillBonusEnabled.Value && Cfg.BonusSwim.Value;
        internal static bool SneakOn => Cfg.SkillBonusEnabled.Value && Cfg.BonusSneak.Value;
        internal static bool RideOn => Cfg.SkillBonusEnabled.Value && Cfg.BonusRide.Value;

        /// <summary>Lokaler Spieler, dem dieser SEMan gehört (sonst null).</summary>
        internal static Player LocalOf(SEMan se)
        {
            var p = Player.m_localPlayer;
            if (p == null || se == null || p.GetSEMan() != se) return null;
            return p;
        }

        /// <summary>Reit-Skill (0–100) des Reiters, wenn dieses Tier gerade geritten wird, sonst 0.</summary>
        internal static float RiderLevel(Character c)
        {
            if (c == null || c.IsPlayer() || !c.IsTamed()) return 0f;
            var t = c.GetComponent<Tameable>();
            var s = t != null ? t.m_saddle : null;
            return s != null ? s.GetRiderSkill() * 100f : 0f;
        }
    }

    /// <summary>Tempo: Sprinten, Schwimmen, Schleichen (Spieler) und Reittier.</summary>
    [HarmonyPatch(typeof(SEMan), nameof(SEMan.ApplyStatusEffectSpeedMods))]
    internal static class SEMan_Speed_Bonus
    {
        private static void Postfix(SEMan __instance, ref float speed)
        {
            try
            {
                if (!Cfg.SkillBonusEnabled.Value || speed <= 0f) return;
                var p = SkillBonusMove.LocalOf(__instance);
                if (p != null)
                {
                    if (p.IsSwimming())
                    {
                        if (SkillBonusMove.SwimOn && p.GetSkillLevel(Skills.SkillType.Swim) >= 25f) speed *= 1.10f;
                    }
                    else if (p.IsCrouching() && !p.IsRunning())
                    {
                        if (SkillBonusMove.SneakOn && p.GetSkillLevel(Skills.SkillType.Sneak) >= 25f) speed *= 1.10f;
                    }
                    else if (p.IsRunning() && SkillBonusMove.RunOn)
                    {
                        float lvl = p.GetSkillLevel(Skills.SkillType.Run);
                        if (lvl >= 75f) speed *= 1.10f;
                        else if (lvl >= 25f) speed *= 1.05f;
                    }
                    return;
                }
                if (!SkillBonusMove.RideOn) return;
                var c = Util.GetField(__instance, "m_character") as Character;
                float r = SkillBonusMove.RiderLevel(c);
                if (r >= 100f) speed *= 1.15f;
                else if (r >= 25f) speed *= 1.05f;
            }
            catch (Exception e) { Plugin.LogWarn("Tempo-Bonus: " + e.Message); }
        }
    }

    /// <summary>Laufen: Sprinten kostet weniger Ausdauer (ab 50: -15 %, ab 100: -30 %).</summary>
    [HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifyRunStaminaDrain))]
    internal static class SEMan_RunStamina_Bonus
    {
        private static void Postfix(SEMan __instance, ref float drain)
        {
            if (!SkillBonusMove.RunOn || drain <= 0f) return;
            var p = SkillBonusMove.LocalOf(__instance);
            if (p == null) return;
            float lvl = p.GetSkillLevel(Skills.SkillType.Run);
            if (lvl >= 100f) drain *= 0.70f;
            else if (lvl >= 50f) drain *= 0.85f;
        }
    }

    /// <summary>Schwimmen: kostet ab 50 25 % weniger Ausdauer.</summary>
    [HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifySwimStaminaUsage))]
    internal static class SEMan_SwimStamina_Bonus
    {
        private static void Postfix(SEMan __instance, ref float staminaUse)
        {
            if (!SkillBonusMove.SwimOn || staminaUse <= 0f) return;
            var p = SkillBonusMove.LocalOf(__instance);
            if (p != null && p.GetSkillLevel(Skills.SkillType.Swim) >= 50f) staminaUse *= 0.75f;
        }
    }

    /// <summary>Schwimmen: ab 75 Ausdauer beim Treiben, ab 100 kein Ertrinken.</summary>
    [HarmonyPatch(typeof(Player), "OnSwimming")]
    internal static class Player_OnSwimming_Bonus
    {
        private static void Prefix(Player __instance, Vector3 targetVel, float dt)
        {
            try
            {
                if (!SkillBonusMove.SwimOn || __instance != Player.m_localPlayer) return;
                float lvl = __instance.GetSkillLevel(Skills.SkillType.Swim);
                if (lvl >= 100f) Util.SetField(__instance, "m_drownDamageTimer", 0f);   // Ertrinken zählt nie hoch
                if (lvl >= 75f && targetVel.magnitude <= 0.1f) __instance.AddStamina(5f * dt);
            }
            catch (Exception e) { Plugin.LogWarn("Schwimm-Bonus: " + e.Message); }
        }
    }

    /// <summary>Schleichen: ab 50 bemerken Gegner dich später.</summary>
    [HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifyStealth))]
    internal static class SEMan_Stealth_Bonus
    {
        private static void Postfix(SEMan __instance, ref float stealth)
        {
            if (!SkillBonusMove.SneakOn) return;
            var p = SkillBonusMove.LocalOf(__instance);
            if (p != null && p.GetSkillLevel(Skills.SkillType.Sneak) >= 50f) stealth *= 0.8f;
        }
    }

    /// <summary>Schleichen: ab 100 keine Ausdauer.</summary>
    [HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifySneakStaminaUsage))]
    internal static class SEMan_SneakStamina_Bonus
    {
        private static void Postfix(SEMan __instance, ref float staminaUse)
        {
            if (!SkillBonusMove.SneakOn) return;
            var p = SkillBonusMove.LocalOf(__instance);
            if (p != null && p.GetSkillLevel(Skills.SkillType.Sneak) >= 100f) staminaUse = 0f;
        }
    }

    /// <summary>Schleichen: ab 75 machen Angriffe aus dem Versteck 50 % mehr Schaden (läuft beim Angreifer).</summary>
    [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
    internal static class Character_Damage_Backstab
    {
        private static void Prefix(HitData hit)
        {
            try
            {
                if (!SkillBonusMove.SneakOn || hit == null || hit.m_backstabBonus <= 1f) return;
                var p = Player.m_localPlayer;
                if (p == null || hit.GetAttacker() != p || p.GetSkillLevel(Skills.SkillType.Sneak) < 75f) return;
                hit.m_backstabBonus *= 1.5f;
            }
            catch (Exception e) { Plugin.LogWarn("Schleich-Angriff: " + e.Message); }
        }
    }

    /// <summary>Reiten: ab 50 nimmt das gerittene Tier 20 % weniger Schaden (läuft beim Besitzer des Tieres).</summary>
    [HarmonyPatch(typeof(Character), "RPC_Damage")]
    internal static class Character_RPCDamage_Ride
    {
        private static void Prefix(Character __instance, object[] __args)
        {
            try
            {
                if (!SkillBonusMove.RideOn || __args.Length < 2 || !(__args[1] is HitData hit)) return;
                if (SkillBonusMove.RiderLevel(__instance) >= 50f) hit.ApplyModifier(0.8f);
            }
            catch (Exception e) { Plugin.LogWarn("Reit-Schutz: " + e.Message); }
        }
    }

    /// <summary>Reiten: ab 75 verbraucht das Reittier 25 % weniger Ausdauer.</summary>
    [HarmonyPatch(typeof(Sadle), "UseStamina")]
    internal static class Sadle_UseStamina_Ride
    {
        private static void Prefix(Sadle __instance, ref float v)
        {
            if (SkillBonusMove.RideOn && v > 0f && __instance.GetRiderSkill() >= 0.75f) v *= 0.75f;
        }
    }
}

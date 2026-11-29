using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace Pscht_QoL
{
    /// <summary>
    /// 29 - Überfälle: Hauptschalter und ein Schalter pro Überfall. Wirkt beim Server (dort startet Valheim die Überfälle).
    /// </summary>
    internal static class Raids
    {
        internal static bool Allowed(string name)
        {
            // Nur Überfälle mit Schalter: Boss-Ereignisse, Fimbulwinter und Hildir-Quest bleiben immer erlaubt
            if (name == null || !Cfg.Raids.TryGetValue(name, out var e)) return true;
            return Cfg.RaidsEnabled.Value && e.Value;
        }
    }

    /// <summary>Beim Start alle Überfälle des Spiels ins Log schreiben und für unbekannte einen Schalter anlegen.</summary>
    [HarmonyPatch(typeof(RandEventSystem), "Awake")]
    internal static class RandEventSystem_Awake_Raids
    {
        private static void Postfix(RandEventSystem __instance) => Scan(__instance);

        private static string _last;

        /// <summary>Alle Ereignisse ansehen, unbekannten Überfällen einen Schalter geben, Liste ins Log (nur wenn sie sich geändert hat).</summary>
        internal static void Scan(RandEventSystem __instance)
        {
            if (__instance == null) return;
            try
            {
                var names = new List<string>();
                var other = new List<string>();
                foreach (var ev in __instance.m_events)
                {
                    if (ev == null || string.IsNullOrEmpty(ev.m_name)) continue;
                    if (ev.m_name.StartsWith("hildirboss")) { other.Add(ev.m_name); continue; }   // Hildirs Schwestern (Quest), kein Überfall
                    if (!ev.m_random && ev.m_standaloneInterval <= 0f) { other.Add(ev.m_name); continue; }   // z.B. Hildir-Ereignisse: keine echten Überfälle
                    names.Add(ev.m_name);
                    if (!Cfg.Raids.ContainsKey(ev.m_name) && Plugin.Instance != null)
                        Cfg.RaidEntry(Plugin.Instance.Config, ev.m_name, ev.m_name);
                }
                string key = string.Join(",", names) + "|" + string.Join(",", other);
                if (key == _last) return;
                _last = key;
                Plugin.LogInfo("Überfälle im Spiel: " + string.Join(", ", names));
                if (other.Count > 0) Plugin.LogInfo("Andere Ereignisse (keine zufälligen Überfälle): " + string.Join(", ", other));
                var off = names.Where(n => !Raids.Allowed(n)).ToList();
                if (off.Count > 0) Plugin.LogInfo("Überfälle abgeschaltet: " + string.Join(", ", off));
            }
            catch (Exception e) { Plugin.LogWarn("Überfälle: " + e.Message); }
        }
    }

    /// <summary>Nach dem Einloggen nochmal nachsehen: neuere Überfälle lädt Valheim erst später nach.</summary>
    [HarmonyPatch(typeof(Player), nameof(Player.OnSpawned))]
    internal static class Player_OnSpawned_Raids
    {
        private static void Postfix() { try { RandEventSystem_Awake_Raids.Scan(RandEventSystem.instance); } catch (Exception e) { Plugin.LogWarn("Überfälle: " + e.Message); } }
    }

    /// <summary>Abgeschaltete Überfälle gar nicht erst zur Auswahl stellen (dann kann ein anderer kommen).</summary>
    [HarmonyPatch(typeof(RandEventSystem), "GetPossibleRandomEvents")]
    internal static class RandEventSystem_GetPossible_Raids
    {
        private static void Postfix(List<KeyValuePair<RandomEvent, Vector3>> __result)
        {
            __result?.RemoveAll(kv => kv.Key != null && !Raids.Allowed(kv.Key.m_name));
        }
    }

    /// <summary>Abgeschalteten Überfall nicht starten (auch Überfälle mit eigenem Zeitplan). Nur auf dem Server.</summary>
    [HarmonyPatch(typeof(RandEventSystem), "SetRandomEvent")]
    internal static class RandEventSystem_SetRandomEvent_Raids
    {
        private static bool Prefix(RandomEvent ev)
        {
            if (ev == null || ZNet.instance == null || !ZNet.instance.IsServer() || Raids.Allowed(ev.m_name)) return true;
            Plugin.LogInfo("Überfall verhindert: " + ev.m_name);
            return false;
        }
    }
}

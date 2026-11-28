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
            if (!Cfg.RaidsEnabled.Value) return false;
            return name == null || !Cfg.Raids.TryGetValue(name, out var e) || e.Value;
        }
    }

    /// <summary>Beim Start alle Überfälle des Spiels ins Log schreiben und für unbekannte einen Schalter anlegen.</summary>
    [HarmonyPatch(typeof(RandEventSystem), "Awake")]
    internal static class RandEventSystem_Awake_Raids
    {
        private static void Postfix(RandEventSystem __instance)
        {
            try
            {
                var names = new List<string>();
                var other = new List<string>();
                foreach (var ev in __instance.m_events)
                {
                    if (ev == null || string.IsNullOrEmpty(ev.m_name)) continue;
                    if (!ev.m_random && ev.m_standaloneInterval <= 0f) { other.Add(ev.m_name); continue; }   // z.B. Hildir-Ereignisse: keine echten Überfälle
                    names.Add(ev.m_name);
                    if (!Cfg.Raids.ContainsKey(ev.m_name) && Plugin.Instance != null)
                        Cfg.RaidEntry(Plugin.Instance.Config, ev.m_name, ev.m_name);
                }
                Plugin.LogInfo("Überfälle im Spiel: " + string.Join(", ", names));
                if (other.Count > 0) Plugin.LogInfo("Andere Ereignisse (keine zufälligen Überfälle): " + string.Join(", ", other));
                var off = names.Where(n => !Raids.Allowed(n)).ToList();
                if (off.Count > 0) Plugin.LogInfo("Überfälle abgeschaltet: " + string.Join(", ", off));
            }
            catch (Exception e) { Plugin.LogWarn("Überfälle: " + e.Message); }
        }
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

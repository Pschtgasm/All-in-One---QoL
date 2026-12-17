using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Pscht_QoL
{
    /// <summary>
    /// Schneller teleportieren. Valheim wartet bei Portalen immer mindestens 8 Sekunden (Dungeon-Eingang 2) und lädt
    /// dabei nur in kleinen Häppchen: ein Geländestück alle 0,1 s, 100 Objekte alle 1/30 s.
    /// Hier: Gelände am Ziel schon beim Abdunkeln vorbereiten, während des schwarzen Bildschirms mit voller Kraft laden
    /// und weitermachen, sobald die Umgebung am Ziel wirklich fertig ist (nie vorher – sonst fällt man durch den Boden).
    /// </summary>
    internal static class FastTeleport
    {
        private const float DungeonWait = 0.3f;        // Dungeon-Tür: kein schwarzer Bildschirm
        private const float PortalFade = 1.05f;        // Portal: so lange dauert das Abdunkeln

        private static readonly AccessTools.FieldRef<Player, bool> Teleporting = AccessTools.FieldRefAccess<Player, bool>("m_teleporting");
        private static readonly AccessTools.FieldRef<Player, bool> Distant = AccessTools.FieldRefAccess<Player, bool>("m_distantTeleport");
        private static readonly AccessTools.FieldRef<Player, float> Timer = AccessTools.FieldRefAccess<Player, float>("m_teleportTimer");
        private static readonly AccessTools.FieldRef<Player, Vector3> Target = AccessTools.FieldRefAccess<Player, Vector3>("m_teleportTargetPos");

        private static readonly List<ZDO> Near = new List<ZDO>();
        private static int _lastCount;
        private static float _calm;
        private static bool _running;
        private static float _start, _ground;

        /// <summary>Gerade Portal-Teleport mit schwarzem Bildschirm, am Ziel angekommen?</summary>
        internal static bool Loading;

        /// <summary>Läuft vor Player.UpdateTeleport: Wartezeit abkürzen.</summary>
        internal static void BeforeUpdate(Player p, float dt)
        {
            if (p != Player.m_localPlayer || !Cfg.FastTeleport.Value || !Teleporting(p)) return;
            ref float timer = ref Timer(p);

            if (timer <= 2f)
            {
                _calm = 0f;
                _lastCount = -1;
                if (timer >= (Distant(p) ? PortalFade : DungeonWait)) timer = 2.001f;   // jetzt schon ans Ziel setzen
                return;
            }
            if (!Distant(p) || timer >= 8f) return;

            // Fertig, wenn am Ziel alles steht und eine Weile nichts Neues mehr dazukommt.
            // Auf einem Server kommen die Bauteile erst nach und nach an, dort länger warten.
            Vector3 target = Target(p);
            bool ready = ZNetScene.instance.IsAreaReady(target);
            Near.Clear();
            ZDOMan.instance.FindSectorObjects(ZoneSystem.GetZone(target), new SimulationDistance(1, 0), Near);
            if (!ready || Near.Count != _lastCount) _calm = 0f; else _calm += dt;
            _lastCount = Near.Count;
            Near.Clear();
            float need = ZNet.instance != null && ZNet.instance.IsServer() ? 0.1f : 1f;
            if (_calm >= need) timer = 8.001f;
        }

        /// <summary>Jedes Bild: während des schwarzen Bildschirms so viel laden wie möglich.</summary>
        internal static void Tick()
        {
            var p = Player.m_localPlayer;
            if (p == null || ZoneSystem.instance == null || ZNetScene.instance == null || ZNet.instance == null) { _running = false; return; }
            if (!Teleporting(p) || !Distant(p) || !Cfg.FastTeleport.Value)
            {
                Loading = false;
                if (_running)
                {
                    _running = false;
                    if (!Teleporting(p))
                        Plugin.LogInfo("Teleport: " + (Time.realtimeSinceStartup - _start).ToString("0.0") + " s (Gelände fertig nach " +
                                       (_ground > 0f ? (_ground - _start).ToString("0.0") : "?") + " s)");
                }
                return;
            }
            Vector3 target = Target(p);
            Loading = false;
            if (!_running)
            {
                _running = true;
                _start = Time.realtimeSinceStartup;
                _ground = 0f;
                PrepareTerrain(target);
            }
            if (Timer(p) <= 2f) return;

            // Erst schneller laden, wenn das Spiel den neuen Ort kennt
            Vector3 here = ZNet.instance.GetReferencePosition();
            if (Utils.DistanceXZ(here, target) > 10f) return;
            Loading = true;
            if (_ground <= 0f && ZoneSystem.instance.IsActiveAreaLoaded()) _ground = Time.realtimeSinceStartup;
        }

        /// <summary>Gelände rund ums Ziel schon im Hintergrund berechnen lassen (nächste Stücke zuerst).</summary>
        private static void PrepareTerrain(Vector3 target)
        {
            var prefab = Util.GetField(ZoneSystem.instance, "m_zonePrefab") as GameObject;
            var map = prefab != null ? prefab.GetComponentInChildren<Heightmap>() : null;
            if (map == null) return;
            var zone = ZoneSystem.GetZone(target);
            for (int ring = 0; ring <= 1; ring++)      // 9 Stücke, das Spiel merkt sich höchstens 16
                for (int y = -ring; y <= ring; y++)
                    for (int x = -ring; x <= ring; x++)
                    {
                        if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) != ring) continue;
                        var id = new Vector2s(zone.x + x, zone.y + y);
                        if (ZoneSystem.instance.IsZoneLoaded(id)) continue;
                        HeightmapBuilder.instance.IsTerrainReady(ZoneSystem.GetZonePos(id), map.m_width, map.m_scale, map.IsDistantLod, WorldGenerator.instance);
                    }
        }
    }

    // Beim schwarzen Bildschirm: Gelände jedes Bild statt alle 0,1 s, Objekte jedes Bild statt alle 1/30 s und mehr auf einmal.
    // Alles über die normalen Abläufe des Spiels, nur öfter.
    [HarmonyPatch(typeof(ZoneSystem), "Update")]
    internal static class ZoneSystem_Update_Fast
    {
        private static readonly AccessTools.FieldRef<ZoneSystem, float> Timer = AccessTools.FieldRefAccess<ZoneSystem, float>("m_updateTimer");
        private static void Prefix(ZoneSystem __instance) { if (FastTeleport.Loading) Timer(__instance) = 1f; }
    }

    [HarmonyPatch(typeof(ZNetScene), "Update")]
    internal static class ZNetScene_Update_Fast
    {
        private static readonly AccessTools.FieldRef<ZNetScene, float> Timer = AccessTools.FieldRefAccess<ZNetScene, float>("m_createDestroyTimer");
        private static void Prefix(ZNetScene __instance) { if (FastTeleport.Loading) Timer(__instance) = 1f; }
    }

    [HarmonyPatch(typeof(ZNetScene), "CreateObjectsSorted")]
    internal static class ZNetScene_CreateObjectsSorted_Fast
    {
        private static void Prefix(ref int maxCreatedPerFrame) { if (FastTeleport.Loading) maxCreatedPerFrame = Mathf.Max(maxCreatedPerFrame, 400); }
    }

    /// <summary>
    /// Absicherung: Wird ein Objekt zerstört, ohne dass das Spiel es aus seiner Liste nimmt (z.B. durch einen anderen Mod),
    /// wirft das Spiel ab dann jedes Bild einen Fehler und lädt nichts mehr richtig (Teleport hängt). Solche Leichen entfernen.
    /// </summary>
    [HarmonyPatch(typeof(ZNetScene), "RemoveObjects")]
    internal static class ZNetScene_RemoveObjects_Clean
    {
        private static readonly AccessTools.FieldRef<ZNetScene, Dictionary<ZDO, ZNetView>> Instances =
            AccessTools.FieldRefAccess<ZNetScene, Dictionary<ZDO, ZNetView>>("m_instances");
        private static readonly List<ZDO> Dead = new List<ZDO>();

        private static void Prefix(ZNetScene __instance)
        {
            var all = Instances(__instance);
            foreach (var kv in all) if (kv.Value == null || kv.Value.GetZDO() == null) Dead.Add(kv.Key);
            if (Dead.Count == 0) return;
            foreach (var z in Dead) all.Remove(z);
            Plugin.LogInfo("Ladeliste: " + Dead.Count + " kaputte Einträge entfernt");
            Dead.Clear();
        }
    }

    [HarmonyPatch(typeof(Player), "UpdateTeleport")]
    internal static class Player_UpdateTeleport_Fast
    {
        private static void Prefix(Player __instance, float dt) => FastTeleport.BeforeUpdate(__instance, dt);
    }
}

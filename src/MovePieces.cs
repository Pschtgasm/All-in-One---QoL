using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Pscht_QoL
{
    /// <summary>
    /// Möbel, Kisten (auch volle) und Stationen verschieben, ohne sie abzureißen.
    /// Hammer in der Hand, draufschauen, Taste (Standard N): Die normale Bau-Vorschau erscheint, ein Klick setzt
    /// das Teil um. Dabei wird das Objekt am neuen Platz mit allen gespeicherten Daten (Inhalt, Name, Besitzer,
    /// Füllstand) neu angelegt und das alte entfernt. So sehen es auch alle Mitspieler sofort richtig.
    /// </summary>
    internal static class MovePieces
    {
        private static Piece _target;
        private static Piece _selected;    // Vorlage im Hammer, die gerade als Vorschau dient
        private static Piece _previous;    // was vorher im Hammer ausgewählt war
        private static readonly List<KeyValuePair<GameObject, int>> Layers = new List<KeyValuePair<GameObject, int>>();

        internal static bool Active => _target != null;
        internal static bool IsMoving(Piece selected) => Active && selected != null && selected == _selected;

        internal static void Tick()
        {
            var player = Player.m_localPlayer;
            if (!ReferenceEquals(_target, null))
            {
                // weg (abgerissen, außer Sichtweite), Hammer weggesteckt oder anderes Teil gewählt → abbrechen
                if (_target == null) { Clear(); Msg(L.T("Verschieben abgebrochen", "Moving cancelled")); }
                else if (player == null || player.IsDead()) Clear();
                else if (!player.InPlaceMode() || player.GetSelectedPiece() != _selected) { Clear(); Msg(L.T("Verschieben abgebrochen", "Moving cancelled")); }
                else Tint(_target.gameObject);
            }
            if (player == null || !Cfg.MoveEnabled.Value || Util.InputBlocked() || InventoryGui.IsVisible()) return;
            if (!Cfg.MoveKey.Value.IsDown()) return;

            if (Active)
            {
                Stop(player);
                Msg(L.T("Verschieben abgebrochen", "Moving cancelled"));
            }
            else if (player.InPlaceMode() && !Hud.IsPieceSelectionVisible()) Start(player);
        }

        private static void Msg(string text)
        {
            if (Player.m_localPlayer != null) Player.m_localPlayer.Message(MessageHud.MessageType.Center, text);
        }

        private static void Start(Player player)
        {
            var piece = player.GetHoveringPiece();
            if (piece == null) { Msg(L.T("Auf ein Möbelstück oder eine Kiste schauen", "Look at a piece of furniture or a chest")); return; }
            if (!CanMove(piece)) { Msg(L.T("Das lässt sich nicht verschieben", "This can't be moved")); return; }
            if (!Allowed(player, piece)) return;

            var before = player.GetSelectedPiece();
            if (!player.SetSelectedPiece(piece))
            {
                Msg(L.T("Dieses Teil kennst du noch nicht (nicht im Hammer)", "You don't know this piece yet (not in the hammer)"));
                return;
            }
            _selected = player.GetSelectedPiece();
            if (_selected == null || Util.PrefabName(_selected.gameObject) != Util.PrefabName(piece.gameObject))
            {
                Clear();
                Msg(L.T("Das lässt sich nicht verschieben", "This can't be moved"));
                return;
            }
            _target = piece;
            _previous = before;

            // Vorschau startet mit der Drehung des Originals
            float step = Util.GetField(player, "m_placeRotationDegrees") is float f && f > 0f ? f : 22.5f;
            Util.SetField(player, "m_placeRotation", Mathf.RoundToInt(piece.transform.eulerAngles.y / step));
            Msg(L.T("Verschieben: Klick = hinstellen, ", "Moving: click = place, ") + Cfg.MoveKey.Value + L.T(" = abbrechen", " = cancel"));
        }

        /// <summary>Möbel, Stationen und Kisten. Keine Portale, Schutzsteine, Schiffe, Karren.</summary>
        private static bool CanMove(Piece p)
        {
            if (p.GetComponent<ZNetView>() == null || !p.m_canBeRemoved) return false;
            if (p.GetComponentInParent<Ship>() != null || p.GetComponentInParent<Vagon>() != null) return false;
            if (p.GetComponent<Rigidbody>() != null || p.GetComponent<ZSyncTransform>() != null) return false;
            if (p.GetComponent<TeleportWorld>() != null || p.GetComponent<PrivateArea>() != null) return false;
            if (p.GetComponent<TombStone>() != null || p.GetComponent<Character>() != null) return false;
            return p.GetComponentInChildren<Container>() != null
                   || p.GetComponentInChildren<ItemStand>() != null
                   || p.GetComponentInChildren<ArmorStand>() != null
                   || p.m_category == Piece.PieceCategory.Furniture
                   || p.m_category == Piece.PieceCategory.Crafting;
        }

        private static bool Allowed(Player player, Piece p)
        {
            var nv = p.GetComponent<ZNetView>();
            if (nv == null || !nv.IsValid()) return false;
            if (Location.IsInsideNoBuildLocation(p.transform.position)) { Msg("$msg_nobuildzone"); return false; }
            if (!PrivateArea.CheckAccess(p.transform.position)) { Msg("$msg_privatezone"); return false; }
            if (Util.Call(player, "CheckCanRemovePiece", p) is bool ok && !ok) return false;   // Werkbank fehlt (Meldung vom Spiel)
            foreach (var c in p.GetComponentsInChildren<Container>())
            {
                if (!Util.CanAccess(c, player.GetPlayerID())) { Msg("$msg_cantopen"); return false; }
                if (c.IsInUse() || nv.GetZDO().GetInt(ZDOVars.s_inUse) == 1) { Msg("$msg_inuse"); return false; }
            }
            return true;
        }

        /// <summary>Teil an die Stelle der Vorschau setzen.</summary>
        internal static void Place(Player player, Vector3 pos, Quaternion rot)
        {
            var piece = _target;
            if (piece == null || !Allowed(player, piece)) return;
            var nv = piece.GetComponent<ZNetView>();
            nv.ClaimOwnership();

            var bed = piece.GetComponent<Bed>();
            bool mySpawn = bed != null && bed.IsCurrent();

            // Neues Objekt mit denselben Daten – erst wenn es wirklich steht, verschwindet das alte
            var old = nv.GetZDO();
            var pkg = new ZPackage();
            old.Serialize(pkg);
            pkg.SetPos(0);
            var zdo = ZDOMan.instance.CreateNewZDO(pos, old.GetPrefab());
            zdo.Deserialize(pkg);
            zdo.SetRotation(rot);
            ZDOMan.instance.SetDirtySector(zdo);   // sonst fehlt es evtl. im nächsten Speicherstand

            var go = Util.Call(ZNetScene.instance, "CreateObject", zdo) as GameObject;
            if (go == null)
            {
                ZDOMan.instance.DestroyZDO(zdo);
                Plugin.LogInfo("Verschieben fehlgeschlagen, Original bleibt stehen: " + piece.name);
                Msg(L.T("Verschieben hat nicht geklappt, alles bleibt wie es war", "Moving failed, everything stays as it was"));
                Stop(player);
                return;
            }
            zdo.Created = true;
            string name = piece.m_name;
            Stop(player);
            nv.Destroy();   // ohne Abriss: nichts fällt heraus, kein Material
            ContainerTracker.Invalidate();

            if (mySpawn)
            {
                var newBed = go.GetComponent<Bed>();
                if (newBed != null) Game.instance.GetPlayerProfile().SetCustomSpawnPoint(newBed.GetSpawnPoint());
            }
            var np = go.GetComponent<Piece>();
            if (np != null) np.m_placeEffect.Create(pos, rot, go.transform);
            player.FaceLookDirection();
            Msg(name + L.T(" verschoben", " moved"));
        }

        /// <summary>Beenden und im Hammer wieder das vorherige Teil auswählen (damit ein zweiter Klick nichts Neues baut).</summary>
        private static void Stop(Player player)
        {
            var prev = _previous;
            Clear();
            if (prev != null && player != null && player.InPlaceMode()) player.SetSelectedPiece(prev);
        }

        private static void Clear()
        {
            if (_target != null)
            {
                try
                {
                    MaterialMan.instance.ResetValue(_target.gameObject, ShaderProps._Color);
                    MaterialMan.instance.ResetValue(_target.gameObject, ShaderProps._EmissionColor);
                }
                catch { }
            }
            _target = null;
            _selected = null;
            _previous = null;
        }

        private static void Tint(GameObject go)
        {
            try
            {
                var col = new Color(0.3f, 0.7f, 1f);
                MaterialMan.instance.SetValue(go, ShaderProps._EmissionColor, col * 0.3f);
                MaterialMan.instance.SetValue(go, ShaderProps._Color, Color.Lerp(Color.white, col, 0.5f));
            }
            catch { }
        }

        // Solange die Vorschau berechnet wird, ist das Original „Luft“: so kann man es auch nur ein Stück rücken.

        internal static void HideOriginal()
        {
            RestoreOriginal();
            if (!Active) return;
            int ghost = LayerMask.NameToLayer("ghost");
            foreach (var col in _target.GetComponentsInChildren<Collider>())
            {
                var go = col.gameObject;
                if (go.layer == ghost) continue;
                Layers.Add(new KeyValuePair<GameObject, int>(go, go.layer));
                go.layer = ghost;
            }
        }

        internal static void RestoreOriginal()
        {
            foreach (var kv in Layers) if (kv.Key != null) kv.Key.layer = kv.Value;
            Layers.Clear();
        }
    }

    [HarmonyPatch(typeof(Player), "UpdatePlacementGhost")]
    internal static class Player_UpdatePlacementGhost_Move
    {
        private static void Prefix(Player __instance)
        {
            if (MovePieces.Active && __instance == Player.m_localPlayer) MovePieces.HideOriginal();
        }
        private static void Finalizer() => MovePieces.RestoreOriginal();
    }

    /// <summary>Verschieben kostet kein Material.</summary>
    [HarmonyPatch(typeof(Player), "HaveRequirements", typeof(Piece), typeof(Player.RequirementMode))]
    internal static class Player_HaveRequirements_Move
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(Player __instance, Piece piece, ref bool __result)
        {
            if (__instance != Player.m_localPlayer || !MovePieces.IsMoving(piece)) return true;
            __result = true;
            return false;
        }
    }

    /// <summary>Klick beim Verschieben: umsetzen statt neu bauen. Ergebnis „false“, damit das Spiel nichts abzieht.</summary>
    [HarmonyPatch(typeof(Player), "TryPlacePiece")]
    internal static class Player_TryPlacePiece_Move
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(Player __instance, Piece piece, ref bool __result)
        {
            if (__instance != Player.m_localPlayer || !MovePieces.IsMoving(piece)) return true;
            Util.Call(__instance, "UpdatePlacementGhost", true);
            // Platz ungültig → das Spiel zeigt selbst die passende Meldung und baut nichts
            if (Util.GetField(__instance, "m_placementStatus")?.ToString() != "Valid") return true;
            var ghost = Util.GetField(__instance, "m_placementGhost") as GameObject;
            __result = false;
            if (ghost != null) MovePieces.Place(__instance, ghost.transform.position, ghost.transform.rotation);
            return false;
        }
    }
}

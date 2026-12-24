using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Pscht_QoL
{
    /// <summary>
    /// Rezept-Suche: Suchfeld über der Rezeptliste (Herstellen und Aufwerten, jede Station).
    /// Gefiltert wird, bevor Valheim die Liste aufbaut – Gruppen, Sortieren und "×N" arbeiten danach ganz normal.
    /// Beim Schließen des Inventars wird das Feld geleert.
    /// </summary>
    internal static class RecipeSearch
    {
        private const float Height = 30f;

        private static readonly MethodInfo UpdatePanel = AccessTools.Method(typeof(InventoryGui), "UpdateCraftingPanel", new[] { typeof(bool) });
        private static readonly FieldInfo BaseSize = AccessTools.Field(typeof(InventoryGui), "m_recipeListBaseSize");

        private static InventoryGui _gui;
        private static RectTransform _list;          // Bereich der Rezeptliste, wird oben um das Feld gekürzt
        private static Vector2 _listOffsetMax;
        private static bool _shrunk;
        private static TMP_InputField _field;
        private static GameObject _clear;
        private static int _lastFocusFrame = -10;

        private static string Query => _field == null ? "" : new string((_field.text ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();

        /// <summary>Wird gerade gesucht? Dann sind alle Rezept-Gruppen aufgeklappt.</summary>
        internal static bool Active => Cfg.RecipeSearchEnabled.Value && Query.Length > 0;

        /// <summary>Wird gerade ins Suchfeld getippt? (1 Bild Nachlauf, damit Esc nicht auch das Inventar schließt)</summary>
        internal static bool Focused => _field != null && (_field.isFocused || Time.frameCount - _lastFocusFrame <= 1);

        internal static void Tick()
        {
            var gui = InventoryGui.instance;
            if (gui == null) return;
            if (_field != null && _field.isFocused) _lastFocusFrame = Time.frameCount;

            if (!Cfg.RecipeSearchEnabled.Value)
            {
                if (_field != null && _field.gameObject.activeSelf)
                {
                    _field.SetTextWithoutNotify("");
                    _field.gameObject.SetActive(false);
                    Shrink(gui, false);
                    Refresh();
                }
                return;
            }

            if (!InventoryGui.IsVisible())
            {
                if (_field != null && _field.text.Length > 0) { _field.SetTextWithoutNotify(""); _clear.SetActive(false); }
                return;
            }

            if (_field == null || _gui != gui) Build(gui);
            if (_field == null) return;
            if (!_field.gameObject.activeSelf) { _field.gameObject.SetActive(true); Shrink(gui, true); Refresh(); }

            if (Cfg.RecipeSearchKey.Value.IsDown() && !Util.InputBlocked()) _field.ActivateInputField();
        }

        /// <summary>Nicht passende Rezepte aus der Liste nehmen (vor dem Aufbau durch Valheim).</summary>
        internal static void Filter(List<Recipe> recipes)
        {
            if (recipes == null || !Active) return;
            var words = Query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            // Erst der Name in der Spielsprache; nur wenn da nichts passt, der englische Prefab-Name
            bool byName = recipes.Any(r => Has(LocalName(r), words));
            recipes.RemoveAll(r => !Has(byName ? LocalName(r) : PrefabName(r), words));
        }

        private static bool Has(string name, string[] words)
        {
            foreach (var w in words)
                if (name.IndexOf(w, StringComparison.CurrentCultureIgnoreCase) < 0) return false;
            return true;
        }

        private static string LocalName(Recipe r)
        {
            if (r == null || r.m_item == null) return "";
            string n = r.m_item.m_itemData.m_shared.m_name;
            return Localization.instance != null ? Localization.instance.Localize(n) : n;
        }

        private static string PrefabName(Recipe r) => r != null && r.m_item != null ? r.m_item.name : "";

        private static void Refresh()
        {
            var gui = InventoryGui.instance;
            if (gui == null || Player.m_localPlayer == null || !InventoryGui.IsVisible()) return;
            try { UpdatePanel?.Invoke(gui, new object[] { false }); }
            catch (Exception e) { Plugin.LogWarn("Rezept-Suche: " + (e.InnerException ?? e).Message); }
        }

        // ---------- Aufbau ----------

        private static void Shrink(InventoryGui gui, bool on)
        {
            if (_list == null || _shrunk == on) return;
            _shrunk = on;
            _list.offsetMax = on ? _listOffsetMax - new Vector2(0f, Height + 2f) : _listOffsetMax;
            if (BaseSize != null && BaseSize.GetValue(gui) is float f) BaseSize.SetValue(gui, f + (on ? -(Height + 2f) : Height + 2f));
        }

        private static void Build(InventoryGui gui)
        {
            if (gui.m_recipeListRoot == null || gui.m_recipeElementPrefab == null) return;
            var nameT = gui.m_recipeElementPrefab.transform.Find("name");
            var src = nameT != null ? nameT.GetComponent<TMP_Text>() : null;
            var scroll = gui.m_recipeListRoot.GetComponentInParent<ScrollRect>(true);
            _list = scroll != null ? scroll.transform as RectTransform : gui.m_recipeListRoot.parent as RectTransform;
            if (src == null || _list == null || _list.parent == null) return;

            _gui = gui;
            _shrunk = false;
            _listOffsetMax = _list.offsetMax;

            var go = new GameObject("PQ_RecipeSearch", typeof(RectTransform), typeof(Image));
            go.SetActive(false);
            go.transform.SetParent(_list.parent, false);
            go.transform.SetAsLastSibling();
            // genau der Streifen, um den die Liste oben gekürzt wird
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(_list.anchorMin.x, _list.anchorMax.y);
            rt.anchorMax = _list.anchorMax;
            rt.offsetMin = new Vector2(_list.offsetMin.x, _listOffsetMax.y - Height);
            rt.offsetMax = _listOffsetMax;
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.55f);

            var area = new GameObject("Text Area", typeof(RectTransform), typeof(RectMask2D));
            area.transform.SetParent(go.transform, false);
            Stretch((RectTransform)area.transform, 8f, 28f);

            var text = MakeText(area.transform, "Text", src, new Color(1f, 0.95f, 0.85f));
            var hint = MakeText(area.transform, "Placeholder", src, new Color(0.85f, 0.78f, 0.6f, 0.6f));
            hint.text = L.T("Rezept suchen …", "Search recipes …");
            hint.fontStyle = FontStyles.Italic;

            _clear = new GameObject("Clear", typeof(RectTransform), typeof(Image), typeof(Button));
            _clear.transform.SetParent(go.transform, false);
            var crt = (RectTransform)_clear.transform;
            crt.anchorMin = new Vector2(1f, 0f); crt.anchorMax = new Vector2(1f, 1f); crt.pivot = new Vector2(1f, 0.5f);
            crt.sizeDelta = new Vector2(28f, 0f); crt.anchoredPosition = Vector2.zero;
            _clear.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);   // unsichtbar, aber anklickbar
            var x = MakeText(_clear.transform, "X", src, new Color(1f, 0.82f, 0.45f));
            x.text = "×"; x.fontSize = 22f; x.alignment = TextAlignmentOptions.Center;

            _field = go.AddComponent<TMP_InputField>();
            _field.targetGraphic = bg;
            _field.textViewport = (RectTransform)area.transform;
            _field.textComponent = text;
            _field.placeholder = hint;
            _field.lineType = TMP_InputField.LineType.SingleLine;
            _field.characterLimit = 40;
            _field.customCaretColor = true;
            _field.caretColor = new Color(1f, 0.82f, 0.45f);
            _field.selectionColor = new Color(1f, 0.6f, 0.2f, 0.4f);
            var nav = _field.navigation; nav.mode = Navigation.Mode.None; _field.navigation = nav;
            _field.SetTextWithoutNotify("");
            _field.onValueChanged.AddListener(s => { _clear.SetActive(s.Length > 0); Refresh(); });
            _clear.GetComponent<Button>().onClick.AddListener(() => _field.text = "");
            _clear.SetActive(false);
            Plugin.LogInfo("Rezept-Suche: Feld über \"" + _list.parent.name + "/" + _list.name + "\"");
        }

        private static void Stretch(RectTransform rt, float left, float right)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, 0f); rt.offsetMax = new Vector2(-right, 0f);
        }

        private static TextMeshProUGUI MakeText(Transform parent, string name, TMP_Text src, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform, 0f, 0f);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.font = src.font;
            t.fontSharedMaterial = src.fontSharedMaterial;
            t.fontSize = 16f;
            t.color = color;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.enableWordWrapping = false;
            t.richText = false;
            t.raycastTarget = false;
            return t;
        }
    }

    [HarmonyPatch(typeof(InventoryGui), "UpdateRecipeList")]
    internal static class InventoryGui_UpdateRecipeList_Search
    {
        private static void Prefix(object[] __args)
        {
            try { RecipeSearch.Filter(__args[0] as List<Recipe>); }
            catch (Exception e) { Plugin.LogWarn("Rezept-Suche: " + e.Message); }
        }
    }

    /// <summary>Beim Tippen im Suchfeld verhält sich das Spiel wie beim Chatten: E, Tab, Zahlen usw. lösen nichts aus.</summary>
    [HarmonyPatch(typeof(Chat), nameof(Chat.HasFocus))]
    internal static class Chat_HasFocus_RecipeSearch
    {
        private static void Postfix(ref bool __result)
        {
            if (!__result && RecipeSearch.Focused) __result = true;
        }
    }
}

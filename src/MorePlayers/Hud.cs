using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;

namespace MorePlayers
{
    // Slot-indexed UI tables of four, grown before the game indexes them with slot 4 or 5.
    internal static class Hud
    {
        const int Cap = Plugin.Capacity;

        // Player.OnNetworkSpawn (77F4F0) reads UIManager.markerLayouts[playerIndex].
        internal static void GrowMarkerLayouts()
        {
            var ui = Singleton<UIManager>.Instance;
            var list = ui == null ? null : ui.markerLayouts;
            if (list == null || list.Count == 0 || list.Count >= Cap) return;
            var last = list[list.Count - 1];
            if (last == null) return;
            int had = list.Count;
            while (list.Count < Cap)
            {
                var copy = Object.Instantiate(last.gameObject, last.transform.parent).GetComponent<UIMarkerLayout>();
                copy.gameObject.name = last.gameObject.name + " (slot " + (list.Count + 1) + ")";
                var root = copy.markerLayoutRoot;
                if (root != null)
                    for (int i = root.childCount - 1; i >= 0; i--)
                        if (root.GetChild(i).GetComponent<InteractionMarker>() != null) Object.Destroy(root.GetChild(i).gameObject);
                if (copy.markers != null) copy.markers.Clear();
                list.Add(copy);
            }
            Plugin.L.LogInfo($"Marker layouts extended from {had} to {Cap}.");
        }

        // UIGameHUD.CreateAgentHealthBar (93FF50) picks a bar prefab by slot.
        internal static void GrowHealthBars(UIGameHUD hud)
        {
            hud.playerHealthBarPrefabs = Cycled(hud.playerHealthBarPrefabs);
            hud.playerClientHealthBarPrefabs = Cycled(hud.playerClientHealthBarPrefabs);
        }

        // The hub: CreateAgentHealthBar picks a bar prefab by slot, UpdateEquipmentTooltips (94A6A0) a tooltip by slot.
        internal static void GrowHubUi(UIGameLevelLobby ui)
        {
            ui.playerHealthBarPrefabs = Cycled(ui.playerHealthBarPrefabs);
            ui.playerClientHealthBarPrefabs = Cycled(ui.playerClientHealthBarPrefabs);
            var a = ui.equipmentTooltips;
            if (a == null || a.Length == 0 || a.Length >= Cap || a[a.Length - 1] == null) return;
            var last = a[a.Length - 1];
            var r = new Il2CppReferenceArray<UIGameLevelLobbyEquipmentTooltip>(Cap);
            for (int i = 0; i < a.Length; i++) r[i] = a[i];
            for (int i = a.Length; i < Cap; i++)
            {
                var copy = Object.Instantiate(last.gameObject, last.transform.parent);
                copy.name = last.gameObject.name + " (slot " + (i + 1) + ")";
                r[i] = copy.GetComponent<UIGameLevelLobbyEquipmentTooltip>();
            }
            ui.equipmentTooltips = r;
        }

        // UIAgentHealthBar.SetTarget (91C060) and HideTarget (919450) index targetMarkers by slot.
        internal static void GrowTargetMarkers(UIAgentHealthBar bar)
        {
            var a = bar.targetMarkers;
            if (a == null || a.Length == 0 || a.Length >= Cap || a[a.Length - 1] == null) return;
            var last = a[a.Length - 1];
            var r = new Il2CppReferenceArray<TargetMarkerOnHealthBar>(Cap);
            for (int i = 0; i < a.Length; i++) r[i] = a[i];
            for (int i = a.Length; i < Cap; i++)
            {
                var copy = Object.Instantiate(last.gameObject, last.transform.parent);
                copy.name = last.gameObject.name + " (slot " + (i + 1) + ")";
                r[i] = copy.GetComponent<TargetMarkerOnHealthBar>();
            }
            bar.targetMarkers = r;
        }

        // UIGroupDialogue.Refresh (971E80) reads playerCursors[i] for every client.
        internal static void GrowDialogueCursors(UIGroupDialogue dialogue)
        {
            var list = dialogue.playerCursors;
            if (list == null || list.Count == 0 || list.Count >= Cap) return;
            var last = list[list.Count - 1];
            if (last == null) return;
            while (list.Count < Cap)
            {
                var copy = Object.Instantiate(last.gameObject, last.transform.parent);
                copy.name = last.gameObject.name + " (slot " + (list.Count + 1) + ")";
                list.Add(copy.GetComponent<UIPlayerCursor>());
            }
        }

        // requiredStabs is 5 - clientCount, which is below one from five players up.
        internal static void FixStabs(UIGroupDialogue dialogue)
        {
            if (dialogue.requiredStabs < 1) dialogue.requiredStabs = 1;
        }

        // UIGroupReady.SetFocus (973FE0) indexes indicators by slot.
        internal static void GrowReadyIndicators(UIGroupReady ready)
        {
            var a = ready.indicators;
            if (a == null || a.Length == 0 || a.Length >= Cap || a[a.Length - 1] == null) return;
            var last = a[a.Length - 1];
            var r = new Il2CppReferenceArray<RectTransform>(Cap);
            for (int i = 0; i < a.Length; i++) r[i] = a[i];
            for (int i = a.Length; i < Cap; i++)
            {
                var copy = Object.Instantiate(last.gameObject, last.parent);
                copy.name = last.gameObject.name + " (slot " + (i + 1) + ")";
                r[i] = copy.GetComponent<RectTransform>();
            }
            ready.indicators = r;
        }

        // SetOutlines (975650) falls back to the slot for an outline above 3; outline sprites exist for 0-3 only.
        internal static void GlyphOutline(UIInputActionGlyph glyph, ref int outline)
        {
            int source = (int)glyph.inputSource;
            if ((uint)outline > 3 && source > (int)UIInputActionGlyph.eInputSource.GLOBAL) outline = source % 4;
        }

        // Share of the bar's width the pages take; the rest keeps the first page's button prompt on screen.
        const float BarWidth = 0.97f;

        // Tallest the pages get, as a share of stock height; above it the names reach the skulls of the bar's frame.
        const float BarTall = 0.93f;

        // UIPlayerInfoBar.Start builds one page per client under pageLayout; four stock pages fill the width.
        internal static void FitInfoBar(UIPlayerInfoBar bar)
        {
            var pages = bar.pages;
            var layout = bar.pageLayout;
            if (pages == null || layout == null || pages.Count <= 4) return;
            var rt = layout.transform.TryCast<RectTransform>();
            if (rt == null) return;
            int n = pages.Count;
            for (int i = 0; i < n; i++) NarrowPage(pages[i], Plugin.BarSlots);
            LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
            float all = Span(rt, n), room = rt.rect.width * BarWidth;
            float k = all > 0f && room > 0f ? Mathf.Min(1f, room / all) : 4f / n;
            float left = float.MaxValue, right = float.MinValue;
            for (int i = 0; i < rt.childCount; i++)
            {
                var page = rt.GetChild(i).TryCast<RectTransform>();
                if (page == null || !page.gameObject.activeSelf) continue;
                float x = page.localPosition.x - page.pivot.x * page.rect.width;
                left = Mathf.Min(left, x);
                right = Mathf.Max(right, x + page.rect.width);
            }
            float centre = left < right ? (left + right) * 0.5f : rt.rect.center.x;
            // Scaling is about the pivot: the pages stay centred on the bar and on its bottom edge.
            float tall = Mathf.Max(k, Mathf.Min(BarTall, k * Plugin.BarStretch));
            rt.anchoredPosition += new Vector2(rt.rect.center.x - k * centre, -(1f - tall) * rt.rect.height * rt.pivot.y);
            rt.localScale = new Vector3(rt.localScale.x * k, rt.localScale.y * tall, rt.localScale.z);
        }

        // Width of the bar's pages as laid out, gaps included.
        static float Span(RectTransform layout, int pages)
        {
            float left = float.MaxValue, right = float.MinValue;
            int seen = 0;
            for (int i = 0; i < layout.childCount && seen < pages; i++)
            {
                var page = layout.GetChild(i).TryCast<RectTransform>();
                if (page == null || !page.gameObject.activeSelf) continue;
                float x = page.localPosition.x - page.pivot.x * page.rect.width;
                left = Mathf.Min(left, x);
                right = Mathf.Max(right, x + page.rect.width);
                seen++;
            }
            return seen == pages ? right - left : 0f;
        }

        // The slot window of a page is injurySlots.Length (Initialise 9D6940, HandleNavigation 9D6140).
        // Returns the page's new width as a share of the old one.
        static float NarrowPage(UIPlayerInfoPage page, int slots)
        {
            if (page == null || slots < 3) return 1f;
            var injuries = page.injurySlots;
            var skills = page.skillSlots;
            if (injuries == null || skills == null || injuries.Length <= slots || skills.Length != injuries.Length) return 1f;
            var root = page.transform.TryCast<RectTransform>();
            var list = injuries[0].transform.parent.TryCast<RectTransform>();
            var other = skills[0].transform.parent.TryCast<RectTransform>();
            if (root == null || list == null || other == null) return 1f;
            var row = list.GetComponent<HorizontalLayoutGroup>();
            var slot = injuries[0].transform.TryCast<RectTransform>();
            if (row == null || slot == null) return 1f;
            float cut = (injuries.Length - slots) * (slot.rect.width + row.spacing);
            float width = root.rect.width;
            if (cut <= 0f || cut >= width) return 1f;
            page.injurySlots = Trimmed(injuries, slots);
            page.skillSlots = Trimmed(skills, slots);
            Narrow(list, cut);
            Narrow(other, cut);
            Narrow(list.parent.TryCast<RectTransform>(), cut);
            Narrow(root, cut);
            NarrowHealth(page, cut);
            page.visualIndexBegin = 0;
            page.visualIndexEnd = slots - 1;
            page.Refresh();
            return (width - cut) / width;
        }

        static Il2CppReferenceArray<UIGameLevelLobbySlot> Trimmed(Il2CppReferenceArray<UIGameLevelLobbySlot> a, int keep)
        {
            var r = new Il2CppReferenceArray<UIGameLevelLobbySlot>(keep);
            for (int i = 0; i < a.Length; i++)
            {
                if (i < keep) r[i] = a[i];
                else if (a[i] != null) a[i].gameObject.SetActive(false);
            }
            return r;
        }

        // The health bar above a page is as wide as the stock page.
        static void NarrowHealth(UIPlayerInfoPage page, float by)
        {
            var health = page.healthBarRoot == null ? null : page.healthBarRoot.transform.TryCast<RectTransform>();
            var fill = page.healthBackground;
            var bar = fill == null ? null : fill.parent.TryCast<RectTransform>();
            if (health == null || bar == null || bar.Pointer == health.Pointer) return;
            float width = bar.rect.width;
            Shorten(health, by);
            for (int i = 0; i < health.childCount; i++)
            {
                var part = health.GetChild(i).TryCast<RectTransform>();
                if (part == null) continue;
                if (part.Pointer == bar.Pointer) Shorten(part, by); else KeepLeft(part, by);
            }
            for (int i = 0; i < bar.childCount; i++)
            {
                var part = bar.GetChild(i).TryCast<RectTransform>();
                if (part == null || Is(part, page.healthBackground) || Is(part, page.healthForeground) || Is(part, page.healthCapped)) continue;
                if (part.rect.width >= width * 0.9f) Shorten(part, by); else KeepLeft(part, by);
            }
        }

        static bool Is(RectTransform a, RectTransform b) => b != null && a.Pointer == b.Pointer;

        // Inside a parent that lost `by` of width on its right: shorter by the same, left edge where it was.
        static void Shorten(RectTransform rt, float by)
        {
            if (rt.anchorMin.x != rt.anchorMax.x) return;
            rt.sizeDelta = new Vector2(rt.sizeDelta.x - by, rt.sizeDelta.y);
            rt.anchoredPosition += new Vector2(by * (rt.anchorMin.x - rt.pivot.x), 0f);
        }

        // Inside the same parent: same size, same distance from the left edge.
        static void KeepLeft(RectTransform rt, float by)
        {
            if (rt.anchorMin.x != rt.anchorMax.x) return;
            rt.anchoredPosition += new Vector2(by * rt.anchorMin.x, 0f);
        }

        static void Narrow(RectTransform rt, float by)
        {
            if (rt == null) return;
            if (rt.anchorMin.x == rt.anchorMax.x) rt.sizeDelta = new Vector2(rt.sizeDelta.x - by, rt.sizeDelta.y);
            var element = rt.GetComponent<LayoutElement>();
            if (element == null) return;
            if (element.preferredWidth > by) element.preferredWidth -= by;
            if (element.minWidth > by) element.minWidth -= by;
        }

        // SetupEnvironment (856790) reads layouts[clientCount - 1].positions[i]; the prefab has one layout per count up to four.
        internal static void GrowTrainerLayouts(UIGameLobbyTrainerRpc rpc)
        {
            var layouts = rpc.layouts;
            if (layouts == null || layouts.Length == 0 || layouts.Length >= Cap) return;
            int stock = layouts.Length;
            var last = layouts[stock - 1];
            if (last == null || last.positions == null || last.positions.Length < 2) return;
            var grown = new Il2CppReferenceArray<LobbyTrainerLayout>(Cap);
            for (int i = 0; i < stock; i++) grown[i] = layouts[i];
            for (int n = stock + 1; n <= Cap; n++)
            {
                var layout = Object.Instantiate(last.gameObject, last.transform.parent).GetComponent<LobbyTrainerLayout>();
                layout.gameObject.name = last.gameObject.name + " (" + n + " players)";
                var pts = layout.positions;
                var template = pts[pts.Length - 1];
                Vector3 a = pts[0].transform.localPosition, b = template.transform.localPosition;
                Vector3 scale = template.transform.localScale * ((float)stock / n);
                var all = new Il2CppReferenceArray<LobbyTrainerLayoutPosition>(n);
                for (int i = 0; i < n; i++)
                {
                    var p = i < pts.Length ? pts[i] : Object.Instantiate(template.gameObject, layout.transform).GetComponent<LobbyTrainerLayoutPosition>();
                    p.gameObject.name = "P" + (i + 1);
                    p.transform.localPosition = Vector3.Lerp(a, b, i / (float)(n - 1));
                    p.transform.localScale = scale;
                    all[i] = p;
                }
                layout.positions = all;
                grown[n - 1] = layout;
            }
            rpc.layouts = grown;
        }

        // HandleStateInitialise (9A6FD0) indexes these by player.
        internal static void GrowTrainerUi(UILobbyTrainer ui)
        {
            var cursors = ui.playerCursors;
            if (cursors != null && cursors.Count > 0 && cursors.Count < Cap && cursors[cursors.Count - 1] != null)
            {
                var last = cursors[cursors.Count - 1];
                while (cursors.Count < Cap)
                    cursors.Add(Object.Instantiate(last.gameObject, last.transform.parent).GetComponent<UIPlayerCursor>());
            }
            var upgrades = Cloned(ui.playerUpgradePages);
            if (upgrades != null) ui.playerUpgradePages = upgrades;
            var groups = Cloned(ui.progressLayoutGroups);
            if (groups != null) ui.progressLayoutGroups = groups;
        }

        static Il2CppReferenceArray<T> Cloned<T>(Il2CppReferenceArray<T> a) where T : Component
        {
            if (a == null || a.Length == 0 || a.Length >= Cap || a[a.Length - 1] == null) return null;
            var last = a[a.Length - 1];
            var r = new Il2CppReferenceArray<T>(Cap);
            for (int i = 0; i < Cap; i++)
                r[i] = i < a.Length ? a[i] : Object.Instantiate(last.gameObject, last.transform.parent).GetComponent<T>();
            return r;
        }

        static Il2CppReferenceArray<T> Cycled<T>(Il2CppReferenceArray<T> a) where T : Il2CppObjectBase
        {
            if (a == null || a.Length == 0 || a.Length >= Cap) return a;
            var r = new Il2CppReferenceArray<T>(Cap);
            for (int i = 0; i < Cap; i++) r[i] = a[i % a.Length];
            return r;
        }
    }
}

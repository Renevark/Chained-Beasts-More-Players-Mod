using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;
using PotionList = Il2CppSystem.Collections.Generic.List<Potion>;

namespace MorePlayers
{
    // Healer, shop, surgeon and trainer screens: per-player prefab tables and row widths made for four.
    internal static class Screens
    {
        const int Cap = Plugin.Capacity;
        const int Stock = 4;

        static bool _again;

        // GeneratePotions (AEFD90) gives five potions and water from three players up; above four, one potion more per extra player.
        internal static void MorePotions(RunDataManager run, int players, int seed, PotionList potions)
        {
            if (_again || players <= Stock || potions == null) return;
            _again = true;
            try
            {
                var more = InjuryGenerator.GeneratePotions(run, players, unchecked(seed * 31 + 17), out _);
                int have = 0;
                bool random = false;
                for (int i = 0; i < potions.Count; i++)
                {
                    if (!potions[i].shared) have++;
                    if ((int)potions[i].injury < 0) random = true;
                }
                int want = have + players - Stock;
                // The second list holds one large, two medium, two small: both mediums first (five 2/3/1, six 2/4/1).
                foreach (int pick in new[] { 1, 2, 3, 4, 0 })
                {
                    if (have >= want || more == null || pick >= more.Count) continue;
                    var p = more[pick];
                    if (p == null || p.shared || Holds(potions, p.injury)) continue;
                    // HasRandomPotion (AF4060): one potion with a negative injury at most.
                    if ((int)p.injury < 0) { if (random) continue; random = true; }
                    int at = 0;
                    while (at < potions.Count && !potions[at].shared && potions[at].HealAmount >= p.HealAmount) at++;
                    potions.Insert(at, p);
                    have++;
                }
                if (have < want) Plugin.L.LogInfo($"Potions: {have} of {want} for {players} players; the pool gave no more.");
            }
            finally { _again = false; }
        }

        // UIReveal reads MusicManager.playerPitches[playerIndex] for each reveal sound.
        internal static void GrowPitches()
        {
            var music = Object.FindObjectOfType<MusicManager>();
            var old = music == null ? null : music.playerPitches;
            if (old == null || old.Length == 0 || old.Length >= Cap) return;
            var pitches = new Il2CppStructArray<int>(Cap);
            for (int i = 0; i < Cap; i++) pitches[i] = old[i % old.Length];
            music.playerPitches = pitches;
        }

        static bool Holds(PotionList potions, InjuryType injury)
        {
            for (int i = 0; i < potions.Count; i++) if (potions[i].injury == injury) return true;
            return false;
        }

        // SetupEnvironment (82C1B0) activates potionPlacements[i] and potionPointLights[i] per potion.
        internal static void HealerRoom(UIGameLobbyDoctorRpc rpc)
        {
            var ui = rpc.uiLobbyDoctor;
            if (ui != null) Grow.List(ui.playerCursors, Cap);
            var run = Object.FindObjectOfType<RunDataManager>();
            int potions = run != null && run.potions != null ? run.potions.Count : 0;
            FitPotions(rpc, potions);
            var places = Grow.Objects(rpc.potionPlacements, potions);
            if (places != null) rpc.potionPlacements = places;
            // OnNetworkSpawn (82A480) takes each light from its placement's children.
            places = rpc.potionPlacements;
            var old = rpc.potionPointLights;
            if (old == null || places == null || old.Length >= potions) return;
            var lights = new Il2CppReferenceArray<Light>(potions);
            for (int i = 0; i < potions; i++)
                lights[i] = i < old.Length ? old[i] : i < places.Length && places[i] != null ? places[i].GetComponentInChildren<Light>(true) : null;
            rpc.potionPointLights = lights;
        }

        const int StockPotions = 6;
        // In units of the stock gap between two potions: a card's width, the tightest gap, the row width that fits the screen.
        const float CardWidth = 0.894f, TightGap = 0.925f, RowWidth = 6.094f;

        static readonly System.Collections.Generic.Dictionary<int, float> _potionWidth = new();
        static float _cardScale = 1f;

        // Potions are spread over potionSpacingWidth and each card follows its potion on screen.
        static void FitPotions(UIGameLobbyDoctorRpc rpc, int potions)
        {
            if (!_potionWidth.TryGetValue(rpc.GetInstanceID(), out float stock)) _potionWidth[rpc.GetInstanceID()] = stock = rpc.potionSpacingWidth;
            _cardScale = 1f;
            rpc.potionSpacingWidth = stock;
            if (potions <= StockPotions) return;
            _cardScale = RowWidth / (TightGap * (potions - 1) + CardWidth);
            rpc.potionSpacingWidth = stock * (potions - 1) * TightGap * _cardScale / (StockPotions - 1);
        }

        // The card indexes these by player; focusedPlayerIndices is new bool[4] in its constructor (97EB5D).
        internal static void HealerCard(UILobbyDoctorSelectionPage card)
        {
            if (_cardScale < 1f) card.transform.localScale = new Vector3(_cardScale, _cardScale, 1f);
            Grow.List(card.playerIndicatorsFocus, Cap);
            Grow.List(card.playerIndicatorsSelected, Cap);
            var focused = card.focusedPlayerIndices;
            if (focused == null || focused.Length < Cap) card.focusedPlayerIndices = new Il2CppStructArray<bool>(Cap);
        }

        // Initialise (98D920) and Refresh (98E010) index all three by player.
        internal static void MissionUi(UILobbyMissions ui)
        {
            var accept = Grow.Array(ui.acceptIndicators, Cap);
            if (accept != null) ui.acceptIndicators = accept;
            var reject = Grow.Array(ui.rejectIndicators, Cap);
            if (reject != null) ui.rejectIndicators = reject;
            var cursors = Grow.Array(ui.playerIndicators, Cap);
            if (cursors != null) ui.playerIndicators = cursors;
            // Initialise (98D920) hides entries 0-3 only; Refresh shows one per client.
            Hide(ui.acceptIndicators);
            Hide(ui.rejectIndicators);
            Hide(ui.playerIndicators);
        }

        static void Hide<T>(Il2CppReferenceArray<T> a) where T : Component
        {
            for (int i = Stock; a != null && i < a.Length; i++)
                if (a[i] != null) a[i].gameObject.SetActive(false);
        }

        // Initialise (98BB10) and Refresh (98C1B0) read playerCursors[player]; Initialise hides entries 0-3 only.
        internal static void OwnerUi(UILobbyEvilOwner ui)
        {
            var cursors = Grow.Array(ui.playerCursors, Cap);
            if (cursors != null) ui.playerCursors = cursors;
            Hide(ui.playerCursors);
        }

        internal static void OwnerPage(UILobbyEvilOwnerPage page)
        {
            var anchors = Grow.Array(page.playerInteractionAnchors, Cap);
            if (anchors != null) page.playerInteractionAnchors = anchors;
        }

        // GenerateOptions (8E7DF0): tax 50 + 25 per player and injury level players + 1 up to four, else 50 and 2.
        // Its caller (7F5AA0) then turns a level of four or more into a forced pick at level 3.
        internal static void OwnerOptions(Il2CppSystem.Collections.Generic.List<EvilOwner.Option> options, int n)
        {
            if (options == null || n <= Stock) return;
            for (int i = 0; i < options.Count; i++)
            {
                var option = options[i];
                if (option == null) continue;
                if (option.Type == EvilOwnerType.TaxPlayerMoney)
                {
                    var tax = option.TryCast<EvilOwner.TaxOption>();
                    if (tax != null && tax.Amount == 50) tax.Amount = 50 + 25 * n;
                }
                else if (option.Type == EvilOwnerType.InjureSinglePlayer)
                {
                    var lists = option.TryCast<EvilOwner.InjuryOption>()?.PlayerInjuries;
                    for (int p = 0; lists != null && p < lists.Length; p++)
                        for (int k = 0; lists[p] != null && k < lists[p].Count; k++)
                            if (lists[p][k] != null && lists[p][k].injuryLevel == 2) lists[p][k].injuryLevel = n + 1;
                }
            }
        }

        internal static void ShopUi(UILobbyShop ui)
        {
            Grow.List(ui.playerCursors, Cap);
            ReadySpots(ui.readyIndicatorTransforms, ui.groupReady);
        }

        // Update (994D50) sends a cursor at the purchase button to readyIndicatorTransforms[player]: the button's own indicators.
        static void ReadySpots(Il2CppSystem.Collections.Generic.List<RectTransform> spots, UIGroupReady ready)
        {
            if (spots == null || spots.Count == 0 || spots.Count >= Cap) return;
            if (ready != null) Hud.GrowReadyIndicators(ready);
            var marks = ready == null ? null : ready.indicators;
            bool same = marks != null && marks.Length >= Cap;
            for (int i = 0; same && i < spots.Count; i++)
                same = spots[i] != null && marks[i] != null && spots[i].Pointer == marks[i].Pointer;
            if (!same) { Grow.List(spots, Cap); return; }
            for (int i = spots.Count; i < Cap; i++) spots.Add(marks[i]);
        }

        internal static void ShopCard(UILobbyShopSelectionPage card) => Grow.List(card.playerIndicatorsFocus, Cap);

        const float CrowdWidth = 2440f, CrowdGap = 30f;

        // UIGameResultCrowd.Initialise (94F0B0) makes one page per client under pageLayout: 400 wide, gap 150.
        internal static void CrowdPages(UIGameResultCrowd ui)
        {
            var pages = ui.pages;
            var group = ui.pageLayout == null ? null : ui.pageLayout.TryCast<HorizontalOrVerticalLayoutGroup>();
            if (pages == null || pages.Count == 0 || group == null) return;
            Tight(group, pages[0].transform.TryCast<RectTransform>(), pages.Count, CrowdWidth, CrowdGap);
        }

        // UIGameResultFinalStats.Initialise (959540) makes one group page per client: 400 wide, gap 150.
        internal static void FinalStatsPages(UIGameResultFinalStats ui)
        {
            var pages = ui.groupPlayerPages;
            var group = ui.groupPlayerPageLayout == null ? null : ui.groupPlayerPageLayout.TryCast<HorizontalOrVerticalLayoutGroup>();
            if (pages == null || pages.Count == 0 || group == null) return;
            Tight(group, pages[0].transform.TryCast<RectTransform>(), pages.Count, CrowdWidth, CrowdGap);
        }

        static readonly System.Collections.Generic.Dictionary<int, float> _rowGap = new();

        // Above four pages: the row's gap shrinks to `gap` and the row scales down only as far as `width` needs.
        static void Tight(HorizontalOrVerticalLayoutGroup group, RectTransform page, int n, float width, float gap, float keepY = 1f)
        {
            var row = group.transform.TryCast<RectTransform>();
            if (!_rowGap.TryGetValue(group.GetInstanceID(), out float stock)) _rowGap[group.GetInstanceID()] = stock = group.spacing;
            group.spacing = n > Stock ? gap : stock;
            Rows.Fit(row, 1f, 1f);
            if (n <= Stock || page == null) return;
            LayoutRebuilder.ForceRebuildLayoutImmediate(row);
            Rows.Fit(row, Mathf.Min(1f, width / (n * page.rect.width + (n - 1) * gap)), keepY);
        }

        const float MeterWidth = 2440f, MeterGap = 80f;

        static readonly System.Collections.Generic.Dictionary<int, Vector2> _meterRow = new();

        // UIGameHUD.InitCrowdMeters (941220): one copy of crowdMeter4P per local player in a row made for four.
        // A layout group ignores its alignment when the children overflow, so the row is widened to hold them.
        internal static void CrowdMeters(UIGameHUD hud)
        {
            var template = hud.crowdMeter4P;
            var row = template == null || template.transform.parent == null ? null : template.transform.parent.TryCast<RectTransform>();
            var group = row == null ? null : row.GetComponent<HorizontalOrVerticalLayoutGroup>();
            if (group == null) return;
            RectTransform first = null;
            int n = 0;
            for (int i = 0; i < row.childCount; i++)
            {
                var child = row.GetChild(i);
                if (!child.gameObject.activeSelf) continue;
                if (n++ == 0) first = child.TryCast<RectTransform>();
            }
            if (_meterRow.TryGetValue(row.GetInstanceID(), out var stock)) row.sizeDelta = stock;
            else _meterRow[row.GetInstanceID()] = stock = row.sizeDelta;
            if (n > Stock && first != null)
            {
                float need = n * first.rect.width + (n - 1) * MeterGap + group.padding.horizontal;
                if (need > row.rect.width) row.sizeDelta = new Vector2(stock.x + need - row.rect.width, stock.y);
            }
            Tight(group, first, n, MeterWidth, MeterGap, 0f);
        }

        internal static void SurgeonUi(UILobbySurgeon ui) => Grow.List(ui.playerCursors, Cap);

        const float SurgeonWidth = 2440f, SurgeonGap = 20f;

        // Pages are 500 wide in a horizontal group with a gap of 100; the stock four fill 2300 of 2560.
        internal static void SurgeonPages(UILobbySurgeon ui)
        {
            var pages = ui.playerPages;
            var group = ui.playerLayoutGroup == null ? null : ui.playerLayoutGroup.TryCast<HorizontalOrVerticalLayoutGroup>();
            if (pages == null || pages.Count == 0 || group == null) return;
            Tight(group, pages[0].transform.TryCast<RectTransform>(), pages.Count, SurgeonWidth, SurgeonGap);
        }

        // SetupEnvironment (847AB0): models 1.15 apart on a line; set piece k is active only when k == players - 1.
        internal static void SurgeonRoom(UIGameLobbySurgeonRpc rpc)
        {
            var models = rpc.playerModels;
            var sets = rpc.perPlayerEnvironments;
            if (models == null || models.Count <= Stock) return;
            int n = models.Count;
            if (sets != null && sets.Length > 0 && n > sets.Length && sets[sets.Length - 1] != null && sets[sets.Length - 1].environment != null)
                sets[sets.Length - 1].environment.SetActive(true);
            float first = models[0].transform.localPosition.x, last = models[n - 1].transform.localPosition.x;
            float k = (float)(Stock - 1) / (n - 1);
            float mid = (first + last) * 0.5f;
            for (int i = 0; i < n; i++)
            {
                var t = models[i].transform;
                var at = t.localPosition;
                at.x = mid + (at.x - mid) * k;
                t.localPosition = at;
            }
        }

        // In canvas units: a progress card with its gap, a TRAIN page's minimum width.
        const float CardColumn = 490f, TrainColumn = 500f;
        // The level-up row shares the screen width between the players: a LEARN button's width and the cursor beside the last one.
        const float UpgradeButton = 408f, CursorRoom = 90f;
        // The experience bar's span with its level cap, as a share of the screen width. Stock: portrait 5.9-21.5%, cap from 23.3%.
        const float BarLeft = 0.203f, BarRight = 0.932f;
        // In canvas units: the level cap's reach left of the bar, and the portrait's move to the left above four players.
        const float CapLead = 223f, PortraitShift = 77f;
        // Above four players the bar's tiles sit on two rows at this scale; the pair's centre is BarRise above the stock bar's.
        const float BarScale = 1.2f, BarRise = 15f;

        // Initialise (9AA0C0) builds 5 experience segments per player; HandleStateTrainingAdvanced (9A8AC0)
        // one progress card under progressLayoutGroups[i] and one TRAIN page under playerLayoutGroup per player.
        internal static void TrainerRows(UILobbyTrainer ui)
        {
            var state = ui.uiState;
            if (state == null) return;
            int n = state.clientCount;
            var groups = ui.progressLayoutGroups;
            if (groups != null && groups.Length > 0 && groups[0] != null)
            {
                for (int i = 0; i < groups.Length; i++)
                    Rows.Width(groups[i], n > Stock ? CardColumn : 0f);
                var cards = ui.progressPages;
                for (int i = 0; cards != null && i < cards.Count; i++)
                    Rows.Width(cards[i], n > Stock ? CardColumn : 0f);
                Rows.FitColumns(groups[0].transform.parent.TryCast<RectTransform>(), n, n > Stock ? CardColumn : 0f);
            }
            if (ui.playerLayoutGroup != null)
                Rows.FitColumns(ui.playerLayoutGroup.transform.TryCast<RectTransform>(), n, n > Stock ? TrainColumn : 0f);
            if (ui.experienceSegmentLayout != null)
            {
                var bar = ui.experienceSegmentLayout.transform.TryCast<RectTransform>();
                float step = Rows.SecondRow(bar, ui.experienceSegmentLayout.TryCast<HorizontalLayoutGroup>(), ui.experienceSegments, n > Stock);
                Rows.FitSpan(bar, n > Stock, BarLeft, BarRight, CapLead, step > 0f ? BarScale : 1f, step > 0f ? step * 0.5f * BarScale + BarRise : 0f);
            }
            if (ui.portraitRoot != null)
                Rows.Shift(ui.portraitRoot.transform.TryCast<RectTransform>(), n > Stock ? -PortraitShift : 0f);
            var upgrades = ui.playerUpgradePages;
            var row = upgrades == null || upgrades.Length == 0 || upgrades[0] == null ? null : upgrades[0].transform.parent.TryCast<RectTransform>();
            if (row != null)
            {
                float width = row.rect.width;
                Rows.Scale(row, n > Stock && width > 2f * CursorRoom ? (width * 0.5f - CursorRoom) / ((n - 1) * 0.5f * width / n + UpgradeButton * 0.5f) : 1f);
            }
        }
    }

    internal static class Grow
    {
        // Appends copies of the last entry, each continuing the spacing and the sibling order of the last two.
        internal static void List<T>(Il2CppSystem.Collections.Generic.List<T> list, int count) where T : Component
        {
            if (list == null || list.Count == 0 || list.Count >= count) return;
            var last = list[list.Count - 1];
            if (last == null) return;
            var previous = list.Count > 1 && list[list.Count - 2] != null ? list[list.Count - 2].transform : null;
            for (int i = 1; list.Count < count; i++)
            {
                var copy = Copy(last.transform, previous, i, list.Count + 1);
                list.Add(copy.GetComponent<T>());
            }
        }

        internal static Il2CppReferenceArray<T> Array<T>(Il2CppReferenceArray<T> a, int count) where T : Component
        {
            if (a == null || a.Length == 0 || a.Length >= count || a[a.Length - 1] == null) return null;
            var last = a[a.Length - 1].transform;
            var previous = a.Length > 1 && a[a.Length - 2] != null ? a[a.Length - 2].transform : null;
            var r = new Il2CppReferenceArray<T>(count);
            for (int i = 0; i < count; i++)
                r[i] = i < a.Length ? a[i] : Copy(last, previous, i - a.Length + 1, i + 1).GetComponent<T>();
            return r;
        }

        internal static Il2CppReferenceArray<GameObject> Objects(Il2CppReferenceArray<GameObject> a, int count)
        {
            if (a == null || a.Length == 0 || a.Length >= count || a[a.Length - 1] == null) return null;
            var last = a[a.Length - 1].transform;
            var r = new Il2CppReferenceArray<GameObject>(count);
            for (int i = 0; i < count; i++)
                r[i] = i < a.Length ? a[i] : Copy(last, null, i - a.Length + 1, i + 1);
            return r;
        }

        // The nth copy of `last`; `previous` is the entry before it and gives the direction in space and among the siblings.
        static GameObject Copy(Transform last, Transform previous, int nth, int slot)
        {
            var parent = last.parent;
            bool ordered = previous != null && previous.parent == parent;
            bool descending = ordered && last.GetSiblingIndex() < previous.GetSiblingIndex();
            var step = ordered ? last.localPosition - previous.localPosition : Vector3.zero;
            int at = last.GetSiblingIndex();
            var copy = Object.Instantiate(last.gameObject, parent);
            copy.name = last.gameObject.name + " (slot " + slot + ")";
            copy.transform.localPosition = last.localPosition + step * nth;
            if (ordered) copy.transform.SetSiblingIndex(descending ? at - (nth - 1) : at + nth);
            return copy;
        }
    }

    internal static class Rows
    {
        static readonly System.Collections.Generic.Dictionary<int, (Vector3 Scale, Vector2 At)> _stock = new();
        static readonly System.Collections.Generic.Dictionary<int, (Vector3 Scale, Vector2 Size)> _columns = new();

        static readonly System.Collections.Generic.Dictionary<int, (float Min, float Preferred, Vector2 Size)> _widths = new();

        // Caps the width of a layout child, both its rect and its layout element; 0 restores the stock values.
        internal static void Width(Component child, float width)
        {
            var rt = child == null ? null : child.transform.TryCast<RectTransform>();
            if (rt == null) return;
            var element = rt.GetComponent<LayoutElement>();
            if (!_widths.TryGetValue(rt.GetInstanceID(), out var stock))
                _widths[rt.GetInstanceID()] = stock = (element == null ? -1f : element.minWidth, element == null ? -1f : element.preferredWidth, rt.sizeDelta);
            bool cap = width > 0f;
            if (element != null)
            {
                element.minWidth = cap && (stock.Min < 0f || stock.Min > width) ? width : stock.Min;
                element.preferredWidth = cap && (stock.Preferred < 0f || stock.Preferred > width) ? width : stock.Preferred;
            }
            rt.sizeDelta = stock.Size;
            if (cap && rt.rect.width > width) rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        }

        // Makes a centred layout row exactly `count` columns wide and scales it back into its stock width; column 0 restores it.
        internal static void FitColumns(RectTransform row, int count, float column)
        {
            if (row == null) return;
            if (_columns.TryGetValue(row.GetInstanceID(), out var stock)) { row.localScale = stock.Scale; row.sizeDelta = stock.Size; }
            else _columns[row.GetInstanceID()] = stock = (row.localScale, row.sizeDelta);
            float width = row.rect.width, need = count * column;
            if (width > 1f && need > width)
            {
                float k = width / need;
                row.sizeDelta = new Vector2(stock.Size.x + need - width, stock.Size.y);
                row.localScale = new Vector3(stock.Scale.x * k, stock.Scale.y * k, stock.Scale.z);
            }
            LayoutRebuilder.MarkLayoutForRebuild(row);
        }

        // Scales a row about its pivot by k when k is below 1; otherwise restores it.
        internal static void Scale(RectTransform row, float k)
        {
            if (row == null) return;
            if (_columns.TryGetValue(row.GetInstanceID(), out var stock)) row.localScale = stock.Scale;
            else _columns[row.GetInstanceID()] = stock = (row.localScale, row.sizeDelta);
            if (k < 1f) row.localScale = new Vector3(stock.Scale.x * k, stock.Scale.y * k, stock.Scale.z);
        }

        // Moves an element sideways from its stock position; 0 puts it back.
        internal static void Shift(RectTransform rt, float dx)
        {
            if (rt == null) return;
            if (!_stock.TryGetValue(rt.GetInstanceID(), out var stock)) _stock[rt.GetInstanceID()] = stock = (rt.localScale, rt.anchoredPosition);
            rt.anchoredPosition = new Vector2(stock.At.x + dx, stock.At.y);
        }

        const string RowName = "MorePlayersRow";
        // Room between the rows for the line and padlock that hang under a tile.
        const float RowGap = 38f;

        // split: the second half of the bar's tiles and its end cap go to a row under it. Returns the rows' distance, 0 for one row.
        internal static float SecondRow(RectTransform bar, HorizontalLayoutGroup layout, Il2CppSystem.Collections.Generic.List<UILobbyTrainerExperienceSegment> tiles, bool split)
        {
            if (bar == null || layout == null || tiles == null) return 0f;
            var held = bar.Find(RowName);
            var row = held == null ? null : held.TryCast<RectTransform>();
            if (!split || tiles.Count < 2)
            {
                if (row == null) return 0f;
                var cap = row.Find("EndCap");
                if (cap != null) { cap.SetParent(bar, false); cap.SetSiblingIndex(1); }
                for (int i = 0; i < tiles.Count; i++)
                    if (tiles[i] != null && tiles[i].transform.parent.Pointer == row.Pointer) tiles[i].transform.SetParent(bar, false);
                row.gameObject.SetActive(false);
                return 0f;
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(bar);
            float step = bar.rect.height + RowGap;
            if (row == null)
            {
                var go = new GameObject(RowName);
                row = go.AddComponent<RectTransform>();
                row.SetParent(bar, false);
                go.layer = bar.gameObject.layer;
                go.AddComponent<LayoutElement>().ignoreLayout = true;
                var group = go.AddComponent<HorizontalLayoutGroup>();
                group.spacing = layout.spacing;
                group.childAlignment = layout.childAlignment;
                group.childControlWidth = layout.childControlWidth;
                group.childControlHeight = layout.childControlHeight;
                group.childForceExpandWidth = layout.childForceExpandWidth;
                group.childForceExpandHeight = layout.childForceExpandHeight;
                group.childScaleWidth = layout.childScaleWidth;
                group.childScaleHeight = layout.childScaleHeight;
                var pad = layout.padding;
                group.padding = new RectOffset(pad.left, pad.right, pad.top, pad.bottom);
                go.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                row.anchorMin = row.anchorMax = row.pivot = new Vector2(0f, 1f);
                Notch(bar.Find("LevelCap"), row);
            }
            row.gameObject.SetActive(true);
            row.sizeDelta = new Vector2(row.sizeDelta.x, bar.rect.height);
            row.anchoredPosition = new Vector2(0f, -step);
            var end = bar.Find("EndCap");
            if (end != null) end.SetParent(row, false);
            int half = (tiles.Count + 1) / 2;
            for (int i = 0; i < tiles.Count; i++)
            {
                var t = tiles[i] == null ? null : tiles[i].transform;
                var home = i < half ? bar : row;
                if (t != null && t.parent.Pointer != home.Pointer) t.SetParent(home, false);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(row);
            return step;
        }

        // The level cap's sprite is the hexagon and the arrow notch in one; this share from the right is the notch.
        const float NotchShare = 0.31f;

        // Starts the second row with the level cap's notch alone.
        static void Notch(Transform cap, RectTransform row)
        {
            if (cap == null) return;
            var notch = Object.Instantiate(cap.gameObject, row);
            notch.name = "Notch";
            for (int i = notch.transform.childCount - 1; i >= 0; i--)
            {
                var part = notch.transform.GetChild(i).gameObject;
                part.SetActive(false);
                Object.Destroy(part);
            }
            var art = notch.GetComponent<Image>();
            if (art == null) { Object.Destroy(notch); return; }
            art.type = Image.Type.Filled;
            art.fillMethod = Image.FillMethod.Horizontal;
            art.fillOrigin = (int)Image.OriginHorizontal.Right;
            art.fillAmount = NotchShare;
            notch.transform.SetAsFirstSibling();
        }

        // Takes a self-sizing bar out of its parent's layout and scales it into a share of the parent's width, at most `most`.
        // lead: how far a child reaches left of the bar's own rect, in the bar's units; rise: its move up from the stock height.
        internal static void FitSpan(RectTransform bar, bool fit, float left, float right, float lead, float most = 1f, float rise = 0f)
        {
            var parent = bar == null ? null : bar.parent.TryCast<RectTransform>();
            if (parent == null) return;
            var element = bar.GetComponent<LayoutElement>();
            if (!fit)
            {
                if (element == null || !element.ignoreLayout) return;
                element.ignoreLayout = false;
                bar.localScale = Vector3.one;
                LayoutRebuilder.MarkLayoutForRebuild(parent);
                return;
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(bar);
            float width = bar.rect.width, room = (right - left) * parent.rect.width;
            if (width < 1f || room < 1f) return;
            if (element == null) element = bar.gameObject.AddComponent<LayoutElement>();
            element.ignoreLayout = true;
            if (!_stock.TryGetValue(bar.GetInstanceID(), out var stock)) _stock[bar.GetInstanceID()] = stock = (bar.localScale, bar.anchoredPosition);
            float k = Mathf.Min(most, room / (width + lead));
            bar.localScale = new Vector3(k, k, 1f);
            float x = left * parent.rect.width + lead * k + width * k * bar.pivot.x - bar.anchorMin.x * parent.rect.width;
            bar.anchoredPosition = new Vector2(x, stock.At.y + rise);
        }

        // Scales a row of per-player elements by k, centred on its own rect; keepY 0 holds the bottom edge, 1 the top.
        // A screen object is reused for the next night, so every call starts from the row's stock scale and position.
        internal static void Fit(RectTransform row, float k, float keepY)
        {
            if (row == null) return;
            if (_stock.TryGetValue(row.GetInstanceID(), out var stock)) { row.localScale = stock.Scale; row.anchoredPosition = stock.At; }
            else _stock[row.GetInstanceID()] = (row.localScale, row.anchoredPosition);
            if (k >= 1f) return;
            LayoutRebuilder.ForceRebuildLayoutImmediate(row);
            float left = float.MaxValue, right = float.MinValue;
            for (int i = 0; i < row.childCount; i++)
            {
                var child = row.GetChild(i).TryCast<RectTransform>();
                if (child == null || !child.gameObject.activeSelf) continue;
                float x = child.localPosition.x - child.pivot.x * child.rect.width;
                left = Mathf.Min(left, x);
                right = Mathf.Max(right, x + child.rect.width);
            }
            float centre = left < right ? (left + right) * 0.5f : row.rect.center.x;
            float y = row.rect.yMin + keepY * row.rect.height;
            row.anchoredPosition += new Vector2(row.rect.center.x - k * centre, (1f - k) * y);
            row.localScale = new Vector3(row.localScale.x * k, row.localScale.y * k, row.localScale.z);
        }
    }
}

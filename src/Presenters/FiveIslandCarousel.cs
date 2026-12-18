using BepInEx.Logging;
using HarmonyLib;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Patches;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Rows = Il2CppSystem.Collections.Generic.List<BiomeSelector>;

namespace KingdomThreeIslands.Presenters;

// Only the live presentation list is extended. Never register a biome in game data.
internal sealed class FiveIslandCarousel(ManualLogSource log)
{
    private const int Marker = -5005;
    private static FiveIslandCarousel? _active;
    private readonly Harmony _hooks = new(PluginInfo.PLUGIN_GUID + ".carousel");
    private BiomeSelect? _menu;
    private Rows? _rows;
    private BiomeSelector? _item;
    private GameObject? _root;
    private Texture2D? _texture;
    private Sprite? _sprite;
    private bool _difficulty;
    private DifficultyData.DifficultyLevel _priorDifficulty;
    private float _homeY;
    private string? _last;
    private int _remaining = 64;
    internal bool DifficultyVisible => _difficulty && _menu != null && _menu.IsShown &&
        _menu._activeScreen == BiomeSelect.Screen.DifficultySelect;

    private long _choiceRevision;
    private Selection? _requested;
    private Selection? _trial;
    internal Selection? Trial => _trial;
#if AUTO_SCENE_DRILL
    internal bool SceneTestHome => _menu != null && _menu.isActiveAndEnabled && _menu.IsShown &&
        !_menu._isChallenge && !_menu._pauseInput && _menu._activeScreen == BiomeSelect.Screen.BiomeSelect &&
        _rows != null && _menu._filteredBiomeSelectors?.Pointer == _rows.Pointer &&
        Loader._Inst?._biomeSelect?.Pointer == _menu.Pointer;
#endif
    internal sealed record Selection(IntPtr Menu, IntPtr Choices, int Center, int Difficulty, long Revision, long SlotRevision);
#if PRIVATE_BLOCK_DRILL
    private Selection? _committed;
    private bool _submitted;
    internal static bool AttachedTo(BiomeSelect menu) => _active is { } self && self._menu == menu &&
        self._rows != null && self._rows.Pointer == menu._filteredBiomeSelectors?.Pointer && self._item != null;
    internal static bool Centered(BiomeSelect menu) => AttachedTo(menu) && _active!.IsCenter(menu) &&
        menu._selectedBiome == Marker;

    // Hold a reversible choice while native skins use the classic art set. The
    // carousel identity is the actual card, never the temporary biome number.
    private Selection? SkinSelection()
    {
        var menu = _menu;
        if (menu == null || !menu.IsShown || !menu.isActiveAndEnabled || menu._pauseInput ||
            menu._isChallenge || !Application.isFocused || menu._activeScreen != BiomeSelect.Screen.SkinSelect ||
            menu._selectedBiome != BiomeHolder.OakAndBirchBiomeIndex || !IsCenter(menu) ||
            Loader._Inst?._biomeSelect?.Pointer != menu.Pointer || menu._filteredSkinSelectors == null ||
            (uint)menu._activeSkinSelectorIndex >= menu._filteredSkinSelectors.Count) return null;
        var skin = menu._filteredSkinSelectors[menu._activeSkinSelectorIndex];
        if (skin == null || menu._lockedSkinSelectors?.Contains(skin) == true) return null;
        return DifficultyChoice(menu);
    }

    private void ReturnToDifficulty(BiomeSelect menu)
    {
        _committed = null;
        _choiceRevision++;
        _difficulty = true;
        menu.BiomeSelected = false;
        menu.SkinSelected = false;
        menu._selectedBiome = Marker;
        menu._targetScreenY = _homeY + menu._screenScrollDist;
        menu._activeScreen = BiomeSelect.Screen.DifficultySelect;
        Trace("private skins back");
    }
#endif

    private static void ChangingDifficulty(BiomeSelect __instance)
    {
        if (_active is { } self && self._menu?.Pointer == __instance.Pointer)
            self._choiceRevision++;
    }

    internal Selection? ReadSelection()
    {
        var menu = _menu;
        if (menu == null || !DifficultyVisible || !menu.isActiveAndEnabled || menu._pauseInput || menu._isChallenge ||
            menu._selectedBiome != Marker || !IsCenter(menu) || Loader._Inst?._biomeSelect?.Pointer != menu.Pointer)
            return null;
        return DifficultyChoice(menu);
    }

    private Selection? DifficultyChoice(BiomeSelect menu)
    {
        var choices = menu._difficultySelectorsList;
        int center = menu._activeDifficultySelectorIndex;
        var level = menu._selectedDifficultyIndex;
        if (choices == null || choices.Count != 5 || (uint)center >= choices.Count || (uint)level > 4 ||
            choices[center].DifficultyIndex != level) return null;
        return new(menu.Pointer, choices.Pointer, center, (int)level, _choiceRevision, CampaignProbePatches.SelectionRevision);
    }

    internal void CancelTrial()
    {
        _requested = null;
        if (_trial != null) Trace("trial closed; start=disabled");
        _trial = null;
    }

    internal void RefreshTrial(bool available)
    {
        if (_requested == null && _trial == null) return;
        if (!available || ReadSelection() != (_trial ?? _requested)) { CancelTrial(); return; }
        if (_requested is not { } choice) return;
        _requested = null;
        _trial = choice;
        Trace($"trial opened difficulty={choice.Difficulty}; start=disabled");
    }

    private void Trace(string message)
    {
        if (_last == message || _remaining <= 0) return;
        _remaining--;
        _last = message;
        CampaignProbePatches.TryLog(log, LogLevel.Info, "Five-island carousel " + message);
    }

    internal void Install()
    {
        if (_active != null) throw new InvalidOperationException("Carousel already active");
        _active = this;
        foreach (var (method, prefix) in new[] {
            (nameof(BiomeSelect.ChangeSelectedDifficulty), nameof(ChangingDifficulty)),
            (nameof(BiomeSelect.MoveScreenVertical), nameof(Vertical)),
            (nameof(BiomeSelect.ResetVariables), nameof(Reset)),
            (nameof(BiomeSelect.ShowBiomeSelect), nameof(Reset)),
            (nameof(BiomeSelect.OnDestroy), nameof(Reset)) })
        {
            var target = AccessTools.DeclaredMethod(typeof(BiomeSelect), method) ?? throw new MissingMethodException(method);
            _hooks.Patch(target, prefix: new HarmonyMethod(typeof(FiveIslandCarousel), prefix));
            if (Harmony.GetPatchInfo(target)?.Prefixes.Count(p => p.owner == _hooks.Id) != 1)
                throw new InvalidOperationException("Carousel registration failed");
        }
        Trace("installed; start=disabled");
    }

    private static void Reset(BiomeSelect __instance)
    {
        if (_active is not { } self || self._menu == null || self._menu.Pointer != __instance.Pointer) return;
        try { self.Detach(); }
        catch (Exception ex) { self.Trace("reset failed=" + ex.GetType().Name); }
    }

    // Native input (including drag/touch and controllers) converges here. Do not
    // let a synthetic biome reach DLC, skin selection or campaign creation.
    private static bool Vertical(BiomeSelect __instance, int __0)
    {
#if PRIVATE_BLOCK_DRILL
        // Do not launch any official card through the private five-island writer,
        // including input arriving before Attach or after a menu reset.
        if (__0 < 0 && ProfileDrill.PrivateIslandLauncher &&
            (!AttachedTo(__instance) || !_active!.IsCenter(__instance) || __instance._isChallenge)) return false;
#endif
        if (_active is not { } self || self._menu == null || self._menu.Pointer != __instance.Pointer) return true;
        try
        {
            var menu = __instance;
#if PRIVATE_BLOCK_DRILL
            if (self._committed is { } choice && choice.Menu == menu.Pointer)
            {
                if (self._submitted || menu._pauseInput || !Application.isFocused) return false;
                if (__0 > 0 && self.IsCenter(menu) && menu._activeScreen is
                    BiomeSelect.Screen.SkinSelect or BiomeSelect.Screen.DifficultySelect)
                {
                    self.ReturnToDifficulty(menu);
                    return false;
                }
                if (__0 >= 0 || self.SkinSelection() != choice ||
                    !ProfileDrill.ConfirmIslandChoice(menu, choice, self.SkinSelection, true)) return false;
                self._submitted = true;
                self.TraceConfirmation(choice);
                return true;
            }
#endif
            if (self._difficulty)
            {
                if (__0 > 0 && menu._activeScreen == BiomeSelect.Screen.DifficultySelect)
                {
                    if (self._trial != null || self._requested != null) { self.CancelTrial(); return false; }
                    self.ReturnHome(menu);
                    self.Trace("back; start=disabled");
                }
                else if (__0 < 0 && self._trial == null && Application.isFocused)
                {
#if PRIVATE_BLOCK_DRILL
                    if (ProfileDrill.AwaitingIslandChoice)
                    {
                        if (self.ReadSelection() is not { } chosen ||
                            !ProfileDrill.ConfirmIslandChoice(menu, chosen, self.ReadSelection, false)) return false;
                        // The selected card remains the custom card. Native skin and
                        // resource loading require a supported art set, never Marker.
                        self._committed = chosen;
                        self._difficulty = false;
                        menu._selectedBiome = BiomeHolder.OakAndBirchBiomeIndex;
                        menu.PopulateSkins();
                        self.Trace($"private skins ready={menu._filteredSkinSelectors != null && (uint)menu._activeSkinSelectorIndex < menu._filteredSkinSelectors.Count}");
                        return true;
                    }
#endif
                    self._requested = self.ReadSelection();
                }
                else self.Trace("confirm blocked; start=disabled");
                return false;
            }
            if (menu._selectedBiome != Marker && !self.IsCenter(menu)) return true;
            if (__0 < 0 && menu._activeScreen == BiomeSelect.Screen.BiomeSelect && menu.IsShown &&
                !menu._isChallenge && !menu._pauseInput && menu._selectedBiome == Marker && self.IsCenter(menu))
            {
                self._priorDifficulty = menu._selectedDifficultyIndex;
                self._homeY = menu._targetScreenY;
                self._difficulty = true;
                menu._targetScreenY = self._homeY + menu._screenScrollDist;
                menu._activeScreen = BiomeSelect.Screen.DifficultySelect;
                self.Trace("difficulty; start=disabled");
            }
            return false;
        }
        catch (Exception ex) { self.Trace("transition failed=" + ex.GetType().Name); return false; }
    }

#if PRIVATE_BLOCK_DRILL
    // The private verifier requires the final choice even after lengthy browsing.
    private void TraceConfirmation(Selection choice) => CampaignProbePatches.TryLog(log, LogLevel.Info,
        $"Five-island carousel private confirmed five=true difficulty={choice.Difficulty}");
#endif
    private void ReturnHome(BiomeSelect menu)
    {
        menu._targetScreenY = _homeY;
        menu._activeScreen = BiomeSelect.Screen.BiomeSelect;
        _difficulty = false;
        // Restore the rotated list and its visible center, not just the enum.
        if (menu._selectedDifficultyIndex == _priorDifficulty) return;
        var choices = menu._difficultySelectorsList;
        int count = choices?.Count ?? 0;
        int center = menu._activeDifficultySelectorIndex;
        if (count is > 0 and <= 32 && (uint)center < (uint)count)
        {
            for (int i = 0; i < count; i++)
            {
                if (choices![i].DifficultyIndex != _priorDifficulty) continue;
                int offset = (i + count - center) % count;
                var side = offset <= count / 2 ? Side.Right : Side.Left;
                int steps = Math.Min(offset, count - offset);
                for (int step = 0; step < steps; step++) menu.ChangeSelectedDifficulty(side, false);
                break;
            }
        }
        if (menu._selectedDifficultyIndex != _priorDifficulty) Trace("restore failed=difficulty");
    }

    private bool IsCenter(BiomeSelect menu) => _rows != null && _item != null &&
        menu._filteredBiomeSelectors?.Pointer == _rows.Pointer &&
        (uint)menu._activeBiomeSelectorIndex < (uint)_rows.Count &&
        _rows[menu._activeBiomeSelectorIndex].Pointer == _item.Pointer;

    internal void Tick()
    {
        var loader = Loader._Inst;
        var menu = loader == null ? null : loader._biomeSelect;
        if (menu == null || !menu.isActiveAndEnabled || !menu.IsShown || menu._isChallenge)
        {
            if (_rows != null) Detach();
            return;
        }
        var rows = menu._filteredBiomeSelectors;
        if (_rows != null && (_menu == null || _menu.Pointer != menu.Pointer || rows?.Pointer != _rows.Pointer)) Detach();
        if (_rows == null)
        {
            if (menu._activeScreen != BiomeSelect.Screen.BiomeSelect || rows == null || rows.Count < 2 ||
                rows.Count > 64 || menu._activeBiomeSelectorIndex != rows.Count / 2 ||
                !MenuProbeSnapshot.IsLauncherVisible(menu._rootCanvasGroup, menu._biomeSelectScreen.gameObject)) return;
            Attach(menu, rows);
        }
        if (_rows == null || _remaining <= 0) return;
        Trace($"screen={menu._activeScreen} count={_rows.Count} center={menu._activeBiomeSelectorIndex} " +
            $"five={IsCenter(menu)} biome={menu._selectedBiome} difficulty={menu._selectedDifficultyIndex} start=disabled");
    }

    private void Attach(BiomeSelect menu, Rows rows)
    {
        int center = rows.Count / 2;
        var source = rows[center];
        if (source.biomeIndex != menu._selectedBiome || source.rectXForm == null ||
            source.rectXForm.parent != menu._biomeSelectorParent || source.audioSource == null) return;
        for (int i = 0; i < rows.Count; i++) if (rows[i].biomeIndex == Marker) return;
        _menu = menu;
        _rows = rows;
        var size = source.rectXForm.rect;
        Trace($"building count={rows.Count} width={menu._biomeSelectorWidth} size={size.width}x{size.height} target={menu._targetBiomeX}");
        using var stream = typeof(FiveIslandCarousel).Assembly.GetManifestResourceStream("FiveIslands.png")!;
        var bytes = new byte[stream.Length];
        if (stream.Read(bytes, 0, bytes.Length) != bytes.Length) throw new InvalidDataException();
        _texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!ImageConversion.LoadImage(_texture, bytes, true)) throw new InvalidDataException();
        _texture.filterMode = FilterMode.Point;
        _sprite = Sprite.Create(_texture, new Rect(0, 0, _texture.width, _texture.height), new Vector2(.5f,.5f),
            100, 0, SpriteMeshType.FullRect);
        _root = new GameObject("FiveIslands");
        _root.SetActive(false);
        _root.layer = source.rectXForm.gameObject.layer;
        var rect = _root.AddComponent<RectTransform>();
        rect.SetParent(menu._biomeSelectorParent, false);
        rect.sizeDelta = new Vector2(size.width, size.height);
        var image = _root.AddComponent<Image>();
        image.sprite = _sprite;
        image.preserveAspect = true;
        image.raycastTarget = false;
        var lockObject = new GameObject("UnusedLock");
        lockObject.SetActive(false);
        lockObject.AddComponent<RectTransform>().SetParent(rect, false);
        var images = new Il2CppSystem.Collections.Generic.List<Image>();
        images.Add(image);
        _item = new BiomeSelector {
            biomeIndex = Marker, rectXForm = rect, audioSource = source.audioSource,
            _biomeMaterial = source._biomeMaterial, _lockMaterial = source._lockMaterial,
            _lockIcon = lockObject.AddComponent<Image>(), _biomeImages = images
        };
        _item.Init();
        _root.SetActive(true);
        rows.Insert(center + 1, _item);
        // The native carousel rotates the first/last sibling, keeping the
        // active index at floor(count/2). Preserve the old center across parity.
        if (rows.Count / 2 != center)
        {
            var last = rows[rows.Count - 1];
            rows.RemoveAt(rows.Count - 1);
            rows.Insert(0, last);
        }
        Align(menu, rows);
        Trace("attached; start=disabled");
    }

    private static void Align(BiomeSelect menu, Rows rows)
    {
        for (int i = 0; i < rows.Count; i++) rows[i].rectXForm.SetAsLastSibling();
        menu._activeBiomeSelectorIndex = rows.Count / 2;
        menu._targetBiomeX = rows.Count % 2 == 0 ? -menu._biomeSelectorWidth / 2 : 0;
    }

    private void Detach()
    {
#if PRIVATE_BLOCK_DRILL
        _committed = null;
        _submitted = false;
#endif
        CancelTrial();
        _choiceRevision++;
        if (_rows != null && _item != null)
        {
            int at = -1;
            for (int i = 0; i < _rows.Count; i++) if (_rows[i].Pointer == _item.Pointer) at = i;
            if (at >= 0)
            {
                _rows.RemoveAt(at);
                if (_menu != null && _menu._filteredBiomeSelectors?.Pointer == _rows.Pointer && _rows.Count > 0)
                {
                    if (_difficulty) ReturnHome(_menu);
                    var selected = _menu._selectedBiome;
                    int index = 0;
                    for (int i = 0; i < _rows.Count; i++) if (_rows[i].biomeIndex == selected) index = i;
                    int shift = (index + _rows.Count - _rows.Count / 2) % _rows.Count;
                    for (int i = 0; i < shift; i++) { var first = _rows[0]; _rows.RemoveAt(0); _rows.Add(first); }
                    Align(_menu, _rows);
                    _menu._selectedBiome = _rows[_rows.Count / 2].biomeIndex;
                }
            }
        }
        _difficulty = false;
        _menu = null;
        _rows = null;
        if (_root != null) { _root.SetActive(false); Object.Destroy(_root); }
        if (_sprite != null) Object.Destroy(_sprite);
        if (_texture != null) Object.Destroy(_texture);
        if (_item?.materialCopy != null) Object.Destroy(_item.materialCopy);
        if (_item?.overlayMaterial != null) Object.Destroy(_item.overlayMaterial);
        _item = null;
    }

    internal void Stop()
    {
        Detach();
        _hooks.UnpatchSelf();
        if (_active == this) _active = null;
    }
}

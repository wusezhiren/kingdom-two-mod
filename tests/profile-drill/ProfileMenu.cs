using KingdomThreeIslands.Patches;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace KingdomThreeIslands.Core;

// Operate the existing in-game menu. Do not create panels, force a slot lookup or confirm a selection.
internal sealed class ProfileMenu(ProfileFixture source, Action<string> note)
{
    private readonly int[] targets = [0, 2, 4, 6, 8, 9, 0];
    private readonly Adapters.FirstSlotPanelReader reader = new();
    private long due, revision, batch;
    private int step = -1, mask;
    private Menu? menu;
    private UI.SaveSlotsMenu? slots;
    private Game? game;
    private IntPtr root, rows, first, level;
    private bool requested, returning, continuing, completed;

    internal void Tick()
    {
        long now = Environment.TickCount64;
        if (completed || now < due) return;
        var current = Managers._Inst?.game;
        var activeLevel = Managers._Inst?._level;
        var world = SceneManager.GetActiveScene();
        var data = GlobalSaveData._loaded;
        var net = NetworkBigBoss._inst;
        if (ProgramDirector.state != ProgramDirector.State.RunningGame || !world.isLoaded || world.name != "main" ||
            current == null || !current.isActiveAndEnabled || activeLevel == null || data == null || Level.isGenerating ||
            IslandSaveData.isSavingGame || IslandSaveData.poppingObjectsToScene || !Application.isFocused ||
            net?._clientCampaignStub != null || net?._clientGlobalStub != null)
        {
            if (requested) throw new InvalidOperationException();
            return;
        }
        if (!source.Matches(data)) throw new InvalidDataException();
        if (!requested)
        {
            if (current.state != Game.State.Playing || !current.InPlayableState) return;
            game = current;
            level = activeLevel.Pointer;
            root = data.Pointer;
            rows = data.campaigns.Pointer;
            first = data.campaigns[0].Pointer;
            revision = CampaignProbePatches.SelectionRevision;
            requested = true;
            Game.ShowMenuIfInGame();
            note("menu requested");
            due = now + 1200;
            return;
        }
        if (game != current || level != activeLevel.Pointer || root != data.Pointer ||
            rows != data.campaigns.Pointer || first != data.campaigns[0].Pointer ||
            revision != CampaignProbePatches.SelectionRevision) throw new InvalidOperationException();
        if (returning)
        {
            if (!continuing)
            {
                if (menu == null || !menu.isActiveAndEnabled || current.state != Game.State.Menu)
                    throw new InvalidOperationException();
                var button = menu.continueButton;
                if (!menu.mainMenu.activeInHierarchy || !menu.mainButtons.activeInHierarchy ||
                    menu.saveSlotsMenu.gameObject.activeInHierarchy || button == null ||
                    !button.isActiveAndEnabled || !button.IsInteractable()) return;
                continuing = true;
                menu.OnButtonContinue();
                note("menu continue requested");
                due = now + 1200;
                return;
            }
            if (current.state != Game.State.Playing || !current.InPlayableState || menu != null && menu.isActiveAndEnabled)
                return;
            completed = true;
            note($"menu resumed revision={revision} sameWorld=true");
            note("menu PASS labels=10 selected=0 confirmed=false");
            ProfileDrill.ArmSaveTrace();
            return;
        }
        if (menu == null)
        {
            if (current.state != Game.State.Menu) return;
#if PRIVATE_BLOCK_DRILL
            if (!ProfileDrill.SurveyPaused(activeLevel)) return;
#endif
            menu = Object.FindObjectsByType<Menu>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Single();
            var button = menu.campaignButton;
            if (!menu.isActiveAndEnabled || !menu.mainMenu.activeInHierarchy || !menu.mainButtons.activeInHierarchy ||
                button == null || !button.isActiveAndEnabled || !button.IsInteractable()) throw new InvalidOperationException();
            menu.OnButtonCampaign();
            note("campaign button");
            due = now + 1200;
            return;
        }
        if (!menu.isActiveAndEnabled || current.state != Game.State.Menu || !menu.saveSlotsMenu.gameObject.activeInHierarchy)
            throw new InvalidOperationException();
        if (step < 0)
        {
            slots = Object.FindObjectsByType<UI.SaveSlotsMenu>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Single();
            batch = CampaignProbePatches.MenuBatch(slots);
            if (batch == 0) throw new InvalidDataException();
        }
        if (slots == null || !slots.isActiveAndEnabled || slots._saveDataPanels.Count != 10 ||
            slots._scrollRect._items.Count != 10 || batch != CampaignProbePatches.MenuBatch(slots) ||
            !MenuProbeSnapshot.TryReadViewport(slots, out var viewport, out _, out _)) throw new InvalidDataException();
        var scroll = slots._scrollRect;
        if (step >= 0)
        {
            if (scroll.IsAnimating || scroll.SelectedIndex != targets[step]) throw new InvalidOperationException();
            int visible = 0;
            for (int i = 0; i < 10; i++)
            {
                var panel = slots._saveDataPanels[i];
                if (!CampaignProbePatches.MatchesSetup(slots, panel, i)) throw new InvalidDataException();
                var seen = MenuProbeSnapshot.TryReadSlot(panel, viewport, out var label, out _);
                if (seen == null) throw new InvalidDataException();
                if (seen == false) continue;
                if (CampaignProbePatches.SlotNumber(label) != (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))
                    throw new InvalidDataException();
                visible |= 1 << i;
            }
            if ((visible & (1 << targets[step])) == 0 || batch != CampaignProbePatches.MenuBatch(slots) ||
                revision != CampaignProbePatches.SelectionRevision) throw new InvalidDataException();
            mask |= visible;
            reader.Observe(slots, data, revision, batch, visible);
            note($"menu step={step} target={targets[step]} revision={revision} batch={batch} visible={visible}");
        }
        if (++step == targets.Length)
        {
            var back = slots.BackButton;
            if (mask != 1023 || back == null || !back.isActiveAndEnabled || !back.IsInteractable())
                throw new InvalidDataException();
            using var read = reader;
            if (!read.TryConfirm(out var panel) || panel.Mapping is not { } mapping || !read.IsCurrent(panel))
            {
                note($"panel binding Rejected reason={read.Reason} writeAllowed=false");
                throw new InvalidDataException();
            }
            note($"panel binding PASS labels=10 native={mapping.NativeSlot} writeAllowed=false");
#if PRIVATE_BLOCK_DRILL
            if (mapping is not { UiSlot: 1, NativeSlot: 0 }) throw new InvalidDataException();
            IslandSceneDrill.CheckCreation(source, () => read.IsCurrent(panel) && current.state == Game.State.Menu &&
                game == Managers._Inst?.game && level == Managers._Inst?._level?.Pointer && Application.isFocused &&
                SceneManager.GetActiveScene() == world && scroll.SelectedIndex == 0, note);
#endif
            // Back 的 Postfix 单独作废旧选择。再有切槽或重开事件时不能继续。
            returning = true;
            slots.OnBackButtonClick();
            var next = CampaignProbePatches.SelectionRevision;
            if (next != checked(revision + 1)) throw new InvalidOperationException();
            note($"menu back before={revision} after={next}");
            if (read.IsCurrent(panel) || read.Reason != "revision") throw new InvalidDataException();
            note("panel snapshot invalidated by=Back writeAllowed=false");
            revision = next;
            due = now + 1200;
            return;
        }
        scroll.SetToIndex(targets[step], false);
        due = now + 2100; // allow at least one independent 1 Hz heartbeat after the scroll settles
    }
}

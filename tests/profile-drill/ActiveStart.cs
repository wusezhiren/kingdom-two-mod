#if PRIVATE_BLOCK_DRILL
using System.Security.Cryptography;
using System.Text.Json;
using HarmonyLib;
using KingdomThreeIslands.Adapters;
using KingdomThreeIslands.Models;
using KingdomThreeIslands.Presenters;
using UnityEngine;
using UnityEngine.SceneManagement;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Core;

internal static partial class ProfileDrill
{
    private static ActiveStart? activeStart;
    internal static bool PrivateIslandLauncher => activeStart?.Launching == true;
    internal static bool AwaitingIslandChoice => !failed && paired && ioPassed && activeStart?.Awaiting == true;
    internal static int VerifiedIsland => !failed && activeStart?.Travel is { Pending: false } t &&
        Managers._Inst?.game?.state == Game.State.Playing && t.MatchesSession() ? t.Current.Current : 0;
    internal static bool ConfirmIslandChoice(BiomeSelect menu, FiveIslandCarousel.Selection choice,
        Func<FiveIslandCarousel.Selection?> read, bool final)
    {
        if (!AwaitingIslandChoice || activeStart == null) return false;
        try { activeStart.Confirm(menu, choice, read, final); return true; }
        catch (Exception error)
        {
            failed = true;
            Note($"failed choice={error.GetType().Name}");
            return false;
        }
    }
    private static void PrepareNewLevel(Level __instance, ref LevelConfig __0, int __1)
    {
        if (activeStart == null || failed) return;
        try { activeStart.Prepare(__instance, ref __0, __1); }
        catch (Exception e) { failed = true; Note($"failed prepare={e.GetType().Name} stage={stage}"); }
    }

    private static void InspectLayout(LevelLayout __instance, LevelConfig __0)
    {
        if (!failed && activeStart?.Travel is { Preview: not null } trip)
        {
            if (!trip.CheckLayout(__instance, __0)) RejectTrip("layout");
            return;
        }
        if (activeStart?.Generation is not { } generation || failed) return;
        var ok = generation.CheckLayout(__instance, __0);
        Note($"active layout={ok} stage={generation.Stage} {generation.Summary}");
    }

    private static void ReleaseConfig()
    {
        activeStart?.Travel?.ReleaseConfig();
        activeStart?.Generation?.Dispose();
    }
    internal static void OnGenerated(Level level)
    {
        if (activeStart == null || failed) return;
        try { activeStart.Generated(level); }
        catch (Exception error) { failed = true; Note($"failed active={error.GetType().Name} stage={stage}"); }
    }

    // Compiled only with private Filer routing. The command is a one-round selector test.
    private sealed partial class ActiveStart
    {
        private int step, rotations;
        private long due;
        private IntPtr root, row, level;
        private IntPtr[] later = [];
        private string previous = "";
        private Identity? id;
        private V? voyage;
        private int frames;
        private FiveIslandChests? chests;
        private FiveIslandArtifacts? artifacts;
        private int placementWrites;
        private string artifactStage = "";
        private int introFrames;
        internal FiveIslandGeneration? Generation;

        internal static ActiveStart? Open(ProfileFixture source)
        {
            var dir = Directory.GetParent(source.Folder)!;
            var cmd = new FileInfo(Path.Combine(dir.FullName, "active-start.txt"));
            if (!cmd.Exists && activeStart == null) return null;
            if (cmd.Exists && (source.Restore || activeStart != null || cmd.LinkTarget != null || cmd.Length != 32 ||
                !Guid.TryParseExact(File.ReadAllText(cmd.FullName), "N", out var round) ||
                round == Guid.Empty || dir.Name != $"round-{round:N}" ||
                Math.Abs((DateTime.UtcNow - cmd.LastWriteTimeUtc).TotalMinutes) > 4))
                throw new InvalidDataException();
            if (activeStart != null) return activeStart;
            var auto = new FileInfo(Path.Combine(dir.FullName, "auto-choice.txt"));
            if (auto.Exists && (auto.LinkTarget != null || auto.Length != 32 ||
                File.ReadAllText(auto.FullName) != File.ReadAllText(cmd.FullName))) throw new IOException();
            return new() { automatic = auto.Exists };
        }

        internal static void InstallGeneration()
        {
            InstallArtifactReservation();
            InstallArtifactRestore();
            FiveIslandArtifactsHost.Install(Hooks);
            var pools = AccessTools.DeclaredMethod(typeof(PoolManager), nameof(PoolManager.InitPools));
            if (pools?.MetadataToken != 0x06006B9A || pools.IsStatic) throw new NotSupportedException();
            Hooks.Patch(pools, postfix: new HarmonyMethod(typeof(ProfileDrill), nameof(WarmMiriam)));
            Hooks.Patch(AccessTools.DeclaredMethod(typeof(Level), nameof(Level.GenerateInternal)),
                prefix: new HarmonyMethod(typeof(ProfileDrill), nameof(PrepareNewLevel)),
                finalizer: new HarmonyMethod(typeof(ProfileDrill), nameof(ReleaseConfig)));
            Hooks.Patch(AccessTools.DeclaredMethod(typeof(LevelLayout), nameof(LevelLayout.Generate)),
                postfix: new HarmonyMethod(typeof(ProfileDrill), nameof(InspectLayout)));
        }

        private GlobalSaveData Guard()
        {
            var data = GlobalSaveData._loaded;
            if (data == null || original == IntPtr.Zero || Filer.agent?.Pointer != original ||
                !paired || !ioPassed || failed || data._currentCampaign != 0 || data._currentChallenge != 0 ||
                data.campaigns.Count != 10 || NetworkBigBoss._inst?._clientCampaignStub != null ||
                NetworkBigBoss._inst?._clientGlobalStub != null || ProgramDirector.reloadingAfterLoadFailure ||
                !data.TryGetCampaign(0, 0, out var item) || item.Pointer != data.campaigns[0].Pointer ||
                item.challengeId != 0 || !AllowedLand(item.currentLand)) throw new InvalidOperationException();
            if (root == IntPtr.Zero)
            {
                if (!fixture.Matches(data) || !IslandFileTable.MatchesV35(out _)) throw new InvalidDataException();
                var names = Enumerable.Range(0, V.Count)
                    .Select(i => IslandSaveData.GetFilePropsForLand(0, i, 0).filename).ToArray();
                if (names.Where((name, i) => name != FormattableString.Invariant($"island-v35-c0-l{i}")).Any())
                    throw new InvalidDataException();
                Volatile.Write(ref islandFiles, names);
                root = data.Pointer;
                later = Enumerable.Range(1, 9).Select(i => data.campaigns[i].Pointer).ToArray();
            }
            if (root != data.Pointer || later.Where((p, i) => p != data.campaigns[i + 1].Pointer).Any() ||
                later.Contains(item.Pointer) || row != IntPtr.Zero && row != item.Pointer) throw new InvalidDataException();
            return data;
        }

        internal void Prepare(Level active, ref LevelConfig config, int seed)
        {
            if (Travel != null)
            {
                PrepareDestination(active, ref config);
                return;
            }
            stage = "new-level";
            var item = Guard().campaigns[0];
            var island = item.CurrentIsland;
            bool fresh = island == null || island.land == 0 && island.isNew && island.objects is not { Count: > 0 };
            Note($"active preparing classic={item.biomeIndex == BiomeHolder.OakAndBirchBiomeIndex} normal={(int)item.difficultyLevel == 2} fresh={fresh}");
            if (step < 3 || level != IntPtr.Zero || active == null || item.biomeIndex != BiomeHolder.OakAndBirchBiomeIndex ||
                (int)item.difficultyLevel != id?.Difficulty || !fresh || Generation != null || id == null || fixture.Restore || writes != 0 ||
                ProgramDirector.state != ProgramDirector.State.BuildingLevel) throw new InvalidDataException();
            row = item.Pointer;
            level = active.Pointer;
            var holder = BiomeHolder.inst;
            var levels = holder.curBiomeData?.levelConfigs;
            Note($"active table entries={levels?.Length} matches={levels is { Length: > 0 } && levels[0] == config} sameOverride={holder.overrideLevelConfig == config}");
            Note($"active source level={Managers._Inst?._level == active} classic={holder.BiomeIndex == BiomeHolder.OakAndBirchBiomeIndex} noOverride={holder.overrideLevelConfig == null} monument={config.islandMonumentID} original={holder.GetConfigFromIndex(0) == config} current={Managers._Inst?.game.currentLevelConfig == config} groups={config.groupCounts.Count} shared={config.sharedBlocksConfigs?.Length}");
            id = id with { Owner = id.Owner with { Seed = seed } };
            voyage = V.Start(id.Owner, 1, new(V.Technology.Wood, id.Owner.CursedBaseline));
            bool Fresh() => Guard().campaigns[0].Pointer == row && Managers._Inst?._level?.Pointer == level && writes == 0;
            chests = new(voyage, Fresh);
            var armedChests = chests.TryArm(active, config);
            Note($"active chests armed={armedChests} stage={chests.Stage} {chests.Summary}");
            if (!armedChests) throw new InvalidDataException();
            Generation = new(voyage, Fresh);
            if (!Generation.TryPrepare(active, ref config)) { stage = "config-" + Generation.Stage; throw new InvalidDataException(); }
            Note("active config " + Generation.Summary);
        }

        internal void Generated(Level active)
        {
            stage = "generated";
            if (Travel != null)
            {
                if (Travel.Preview == null || Travel.Returning || Travel.Generation?.Accepted != true ||
                    destinationChests?.TryApply(active) != true) throw new InvalidDataException();
                Note("travel generated " + Travel.Generation.Summary);
                return;
            }
            if (active.Pointer != level || Generation?.Accepted != true || id == null || voyage == null) throw new InvalidDataException();
            if (chests == null) throw new InvalidDataException();
            var assigned = chests.TryApply(active);
            Note($"active chests assigned={assigned} stage={chests.Stage} {chests.Summary}");
            if (!assigned) throw new InvalidDataException();
            CampaignProgressAdapter.ApplyProgress(Guard().campaigns[0], id, voyage);
            progressDigest = SHA256.HashData(FiveIslandProgressDocument.Encode(id, voyage));
            Note("active generated new=true local=true");
        }

        private bool automatic;
        internal bool Launching => !restarting && Travel == null;
        internal bool Awaiting => !restarting && step < 3 && id == null;
        private static string Rules(int difficulty) => difficulty switch
        {
            0 => "private-peaceful", 1 => "private-easy", 2 => "private-normal",
            3 => "private-hard", 4 => "private-cursed", _ => throw new InvalidDataException()
        };

        private FiveIslandCarousel.Selection? backedUp;
        internal void Confirm(BiomeSelect menu, FiveIslandCarousel.Selection choice,
            Func<FiveIslandCarousel.Selection?> read, bool final)
        {
            if (!Awaiting || fixture.Restore || writes != 0 || !Application.isFocused ||
                !FiveIslandCarousel.AttachedTo(menu) || choice != read() || menu.Pointer != choice.Menu ||
                (final ? backedUp != choice : !FiveIslandCarousel.Centered(menu)) ||
                NetworkBigBoss.IsOnline || NetworkBigBoss.IsClientPresent) throw new InvalidDataException();
            var rootBefore = Guard();
            var archive = Path.Combine(Directory.GetParent(fixture.Folder)!.FullName, "active-backup");
            var path = Path.Combine(archive, ProfileFixture.Global);
            if (backedUp == null)
            {
                if (Directory.Exists(archive)) throw new IOException();
                Directory.CreateDirectory(archive);
                ProfileFixture.CheckFolder(archive);
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                file.Write(fixture.Packed);
                file.Flush(true);
            }
            ProfileFixture.CheckFolder(archive);
            if (new FileInfo(path).LinkTarget != null || !File.ReadAllBytes(path).SequenceEqual(fixture.Packed) ||
                !File.ReadAllBytes(Path.Combine(fixture.Folder, ProfileFixture.Global)).SequenceEqual(fixture.Packed))
                throw new InvalidDataException();
            if (!Awaiting || !Application.isFocused || choice != read() || !FiveIslandCarousel.AttachedTo(menu) ||
                Guard().Pointer != rootBefore.Pointer || writes != 0 || NetworkBigBoss.IsOnline ||
                NetworkBigBoss.IsClientPresent) throw new InvalidDataException();
            if (!final) { backedUp = choice; return; }
            id = new(new(V.ModeId, Guid.NewGuid(), 1, 0, Rules(choice.Difficulty)), choice.Difficulty, 0,
                "private-active", 0, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            step = 3;
            due = Environment.TickCount64 + 1200;
            Note($"entry five confirmed=true backup=true difficulty={choice.Difficulty}");
        }

        internal void Tick()
        {
            RequestArtifactAccess();
            stage = "active-" + step;
            var now = Environment.TickCount64;
            if (now < due) return;
            var menu = Loader._Inst?._biomeSelect;
            var current = $"{ProgramDirector.state} step={step} screen={(menu != null && menu.IsShown ? menu._activeScreen.ToString() : "off")} writes={writes}";
            if (menu != null && menu.IsShown) current += $" paused={menu._pauseInput} biomeDone={menu.BiomeSelected} skinDone={menu.SkinSelected}";
            if (previous != current) { previous = current; Note("active " + current); }
            if (step < 3)
            {
                if (menu == null || !menu.isActiveAndEnabled || !menu.IsShown || menu._pauseInput ||
                    !Application.isFocused || !FiveIslandCarousel.AttachedTo(menu)) return;
                if (menu._isChallenge || writes != 0) throw new InvalidDataException();
                if (menu._activeScreen == BiomeSelect.Screen.SkinSelect)
                {
                    if (!automatic) return;
                    if (step != 2) throw new InvalidDataException();
                    menu.MoveScreenVertical(-1);
                    if (step != 3) throw new InvalidDataException();
                    due = now + 1200;
                    return;
                }
                if (menu.BiomeSelected) return;
                if (step == 0)
                {
                    if (menu._activeScreen != BiomeSelect.Screen.BiomeSelect) return;
                    if (!FiveIslandCarousel.Centered(menu))
                    {
                        if (++rotations > menu._filteredBiomeSelectors.Count) throw new InvalidOperationException();
                        menu.ChangeSelectedBiome(Side.Right, false);
                        due = now + 600;
                        return;
                    }
                    Note("entry five centered=true");
                    step = 1;
                    due = now + 1100;
                    return;
                }
                if (!automatic) return;
                if (!FiveIslandCarousel.Centered(menu)) throw new InvalidOperationException();
                if (step == 1 && menu._activeScreen == BiomeSelect.Screen.BiomeSelect)
                {
                    menu.MoveScreenVertical(-1);
                    step = 2;
                }
                else if (menu._activeScreen == BiomeSelect.Screen.DifficultySelect)
                {
                    menu.MoveScreenVertical(-1);
                }
                else throw new InvalidDataException();
                due = now + 1200;
                return;
            }
            if (ProgramDirector.state != ProgramDirector.State.RunningGame || Level.isGenerating ||
                IslandSaveData.poppingObjectsToScene || IslandSaveData.isSavingGame) return;
            var managers = Managers._Inst;
            if (Travel == null && !restarting && managers != null && managers.game.state == Game.State.Intro && managers.game.InPlayableState &&
                Application.isFocused && managers.game._introSequence != null && ++introFrames == 120)
            {
                if (Generation?.Accepted != true || managers._level?.Pointer != level || Guard().campaigns[0].Pointer != row)
                    throw new InvalidOperationException();
                Note("active intro skip private=true");
                managers.game.AbortIntro();
                return;
            }
            if (managers == null || managers.game.state != Game.State.Playing || !managers.game.InPlayableState ||
                SceneManager.GetActiveScene().name != "main" || !(Time.timeScale > 0)) return;
            var player = managers.kingdom?.playerOne;
            if (player == null || !player.isActiveAndEnabled || !float.IsFinite(player.transform.position.x)) return;
            var data = Guard();
            if (restarting && !surveyed) return;
            if (Travel?.Preview != null)
            {
                TryArrive(managers._level);
                return;
            }
            if (level == IntPtr.Zero || managers._level?.Pointer != level || managers.game.currentLand != (voyage?.Current ?? 1) - 1)
                throw new InvalidDataException();
            if (frames == 0)
            {
                stage = "arm-start";
                if (!player.hasLocalAuthority || id == null || voyage == null || !restarting && Generation?.Accepted != true ||
                    progressDigest == null) throw new InvalidDataException();
                CampaignProgressAdapter.CheckMenu(data.campaigns[0], voyage);
                ArmSaveTrace();
                if (!restarting)
                {
                    artifacts = new(voyage, () => Guard().campaigns[0].Pointer == row &&
                        Managers._Inst?._level?.Pointer == level && Generation?.Accepted == true && player.hasLocalAuthority);
                }
                Note("active armed first=true");
            }
            if (artifacts is { Failed: false, Ready: false } && writes == placementWrites)
            {
                artifacts.Tick(managers._level);
                if (artifacts.Ready && voyage?.Current == 1) ObservePlacedArtifacts();
                if (artifactStage != artifacts.Stage || artifacts.Failed)
                {
                    artifactStage = artifacts.Stage;
                    Note($"active artifacts stage={artifactStage} ready={artifacts.Ready} failed={artifacts.Failed} {artifacts.Summary}");
                    if (artifacts.Failed && artifactStage == "capacity") ReportReservationObstacles();
                }
            }
            if (Travel != null && player.hasLocalAuthority && managers.game.IsPlayerControllable(player))
            {
                TickTravelWorld();
                TickPlayers();
            }
            if (++frames < 30 || step == 5 || !managers.game.IsPlayerControllable(player)) return;
            step = 5;
            if (!restarting)
            {
                if (chests == null) throw new InvalidDataException();
                var visible = chests.CheckVisible(managers._level);
                Note($"active chests visible={visible} stage={chests.Stage} {chests.Summary}");
                if (!visible) throw new InvalidDataException();
            }
            var campaign = data.campaigns[0];
            if (campaign.biomeIndex != BiomeHolder.OakAndBirchBiomeIndex || (int)campaign.difficultyLevel != id?.Difficulty)
                throw new InvalidDataException();
            int Count<T>() where T : UnityEngine.Object => UnityEngine.Object.FindObjectsByType<T>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
            if (!player.hasLocalAuthority || !restarting && (Count<BeggarCamp>() != 3 || Count<MerchantSpawner>() != 1))
                throw new InvalidDataException();
            var world = managers.world;
            Note($"active winter forests={Count<Forest>()} items={Count<ForestItem>()} boarResource={world != null && world.boarSpawnGroupPrefab != null}");
            if (world != null)
                Note($"active season winter={world.IsWinter} boarThisSeason={world.hasSpawnedBoarThisSeason} group={world.boarSpawnGroup != null} bushes={Count<BoarSpawnGroup>()} boars={Count<Boar>()}");
            if (restarting)
            {
                stage = "reload-chest";
                if (!CheckRestoredGems()) throw new InvalidDataException();
                if (ResumeLand != 0)
                    Note($"active restart PASS playable=true island={ResumeLand + 1} gemsVerified=true isolated=true");
                else Note(ExpectedGemChestUnopened
                    ? "active restart PASS playable=true chest=3 unopened=true isolated=true"
                    : "active restart PASS playable=true chest=0 unopened=false isolated=true");
            }
            EnableTravel();
            Note($"active playable PASS player=true local={player.hasLocalAuthority} camps={Count<BeggarCamp>()} merchants={Count<MerchantSpawner>()} chests={Count<Chest>()} isolated=true");
        }
    }
}
#endif

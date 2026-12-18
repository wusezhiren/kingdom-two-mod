#if PRIVATE_BLOCK_DRILL
using HarmonyLib;
using KingdomThreeIslands.Adapters;
using KingdomThreeIslands.Models;
using UnityEngine;
using UnityEngine.SceneManagement;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using Filter = Level.__c__DisplayClass50_1;
using Object = UnityEngine.Object;
using Reserve = KingdomThreeIslands.Adapters.FiveIslandArtifactsReservation;
using Tiles = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Tile>;

namespace KingdomThreeIslands.Core;

internal static partial class ProfileDrill
{
    private sealed record ScatterScope(ActiveStart Host, Level Active, HashSet<IntPtr> Tiles)
    {
        internal int Exclusions;
    }

    [ThreadStatic] private static ScatterScope? scatterScope;

    private static void InstallArtifactReservation()
    {
        var scatter = AccessTools.DeclaredMethod(typeof(Level), nameof(Level.AddScatteredObjects),
            [typeof(Tiles), typeof(ChallengeData)]);
        var predicate = AccessTools.DeclaredMethod(typeof(Filter), nameof(Filter._AddScatteredObjects_b__0),
            [typeof(Tile)]);
        if (scatter?.MetadataToken != 0x06004B85 || predicate?.MetadataToken != 0x0600ED7B ||
            predicate.IsStatic || scatter.IsStatic || scatter.ReturnType != typeof(void) ||
            predicate.ReturnType != typeof(bool)) throw new NotSupportedException();
        Hooks.Patch(scatter, prefix: new HarmonyMethod(typeof(ProfileDrill), nameof(BeginArtifactScatter)),
            finalizer: new HarmonyMethod(typeof(ProfileDrill), nameof(EndArtifactScatter)));
        Hooks.Patch(predicate, postfix: new HarmonyMethod(typeof(ProfileDrill), nameof(FilterArtifactScatter)));
    }

    private sealed partial class ActiveStart
    {
        private bool reservationTried;
        private B.Span[] reservedGround = [];

        private void ReportReservationObstacles()
        {
            try
            {
                var active = Managers._Inst?._level;
                if (reservedGround.Length == 0 || active == null || active.Pointer != level ||
                    voyage?.Current != 1 || !LevelTerrainReader.TrySampleActive(active, out var sample) ||
                    !LevelTerrainReader.TryReadActive(active, sample, out var bounds)) return;
                var survey = ActiveIslandSurvey.Read(active, sample, bounds);
                var frame = new B.Frame(sample.Origin, sample.Scale);
                foreach (var window in reservedGround)
                    Note("active reserve blocked " + survey.Describe(frame.ToLocal(window)));
            }
            catch (Exception error) { Note($"active reserve diagnostic={error.GetType().Name}"); }
        }

        internal bool Reservable(Level active)
        {
            if (failed || id == null || !FiveIslandResumeIdentity.Valid(id) || active == null ||
                !Reserve.Eligible(voyage, id.Owner, id.NativeSlot, id.Challenge, restarting || fixture.Restore,
                    Travel != null, writes, Generation?.Accepted == true,
                    !NetworkBigBoss.IsOnline && !NetworkBigBoss.IsClientPresent, level, active.Pointer) ||
                Managers._Inst?._level != active ||
                Managers._Inst.game?.currentLand != 0 || !Level.isGenerating ||
                ProgramDirector.state != ProgramDirector.State.BuildingLevel ||
                IslandSaveData.poppingObjectsToScene || IslandSaveData.isSavingGame ||
                reader?.folder != fixture.Folder || writer?.folder != fixture.Scratch ||
                Filer.agent.Cast<Filer.DotNetAgent>().folder != originalFolder) return false;
            var item = Guard().campaigns[0];
            var first = item._islands is { Count: > 0 } ? item._islands[0] : null;
            return row != IntPtr.Zero && item.Pointer == row && item.currentLand == 0 &&
                item.biomeIndex == BiomeHolder.OakAndBirchBiomeIndex &&
                (int)item.difficultyLevel == id.Difficulty &&
                (first == null || first.land == 0 && first.isNew && first.objects is not { Count: > 0 });
        }

        internal ScatterScope? PrepareScatter(Level active, Tiles tiles)
        {
            if (reservationTried || !Reservable(active)) return null;
            reservationTried = true;
            var scene = active.gameObject.scene;
            if (!scene.IsValid() || !scene.isLoaded || scene.handle != SceneManager.GetActiveScene().handle ||
                tiles == null || tiles.Length is < 2 or > 4096) return null;
            var ground = new Reserve.Ground[tiles.Length];
            for (int i = 0; i < tiles.Length; i++)
            {
                var tile = tiles[i];
                if (tile == null || tile.gameObject.scene.handle != scene.handle || !tile.gameObject.activeInHierarchy ||
                    !tile.transform.IsChildOf(active.transform)) return null;
                var lo = tile.GetLeft();
                var hi = tile.GetRight();
                var width = tile.GetWidth();
                var x = tile.transform.position.x;
                if (!float.IsFinite(x) || x < lo || x > hi || !float.IsFinite(width) ||
                    Math.Abs(hi - lo - width) >= .001f) return null;
                ground[i] = new(tile.Pointer, new(lo, hi), !tile.noGround);
            }
            void Coverage(string name, Reserve.Ground[] sample)
            {
                var ordered = sample.OrderBy(t => t.Range.Left).ToArray();
                var gaps = ordered.Zip(ordered.Skip(1), (a,b) => b.Range.Left - a.Range.Right).ToArray();
                Note($"active reserve {name} invalid={ordered.Count(t => !t.Range.Valid)} overlaps={gaps.Count(d => d < -.001f)} gaps={gaps.Count(d => d > .001f)} span={ordered[^1].Range.Right-ordered[0].Range.Left:F1}");
            }
            Coverage("raw", ground);
            T[] Here<T>() where T : Component =>
                Object.FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                    .Where(o => o.gameObject.scene.handle == scene.handle).ToArray();
            var fires = Here<Campfire>();
            var camps = Here<BeggarCamp>();
            var merchants = Here<MerchantSpawner>();
            if (fires.Length != 1 || camps.Length != 3 || merchants.Length != 1)
            {
                Note($"active reserve anchors fire={fires.Length} camps={camps.Length} merchants={merchants.Length}");
                return null;
            }
            var occupied = new List<B.Span>();
            void Protect(IEnumerable<Component> components, float radius)
            {
                foreach (var component in components)
                {
                    var x = component.transform.position.x;
                    occupied.Add(new(x - radius, x + radius));
                }
            }
            Protect(camps, 12);
            Protect(merchants, 12);
            Protect(Here<Portal>(), 8);
            Protect(Here<CliffPortalState>(), 8);
            Protect(Here<Chest>(), 3);
            Protect(Here<Statue>(), 5);
            Protect(Here<Cabin>(), 6);
            Protect(Here<Shipyard>(), 7);
            Protect(Here<SteedSpawn>(), 3);
            Protect(Here<ForestItem>().Where(item => !ActiveIslandSurvey.Backdrop(item)), 2);
            // Native block markers can spawn trees independently of tile scatter.
            Protect(Here<ForcedScatterObject>(), 2);
            Protect(Here<Wall>().Where(wall => wall.level > 0), 3);
            Protect(Here<Tower>().Where(tower => tower.level > 0), 4);
            Protect(Here<Farmhouse>(), 5);
            Protect(Here<HermesDock>(), 6);
            Protect(Here<EraUpgradeBuilding>(), 5);
            if (!Reserve.TryReserve(ground, fires[0].transform.position.x, occupied.ToArray(), out var selected))
            {
                Note($"active reserve capacity=false tiles={ground.Length} occupied={occupied.Count}");
                return null;
            }
            var windows = new List<B.Span>();
            foreach (var tile in ground.Where(g => selected.Contains(g.Tile)).OrderBy(g => g.Range.Left))
            {
                if (windows.Count == 0 || tile.Range.Left > windows[^1].Right + .001f) windows.Add(tile.Range);
                else windows[^1] = new(windows[^1].Left, tile.Range.Right);
            }
            if (!Reservable(active)) return null;
            reservedGround = windows.ToArray();
            var center = fires[0].transform.position.x;
            Note("active reserve windows=" + string.Join(",", windows.Select(w =>
                FormattableString.Invariant($"{w.Left-center:F1}..{w.Right-center:F1}"))));
            return new(this, active, selected);
        }
    }

    private static void BeginArtifactScatter(Level __instance, Tiles __0, ChallengeData __1, out ScatterScope? __state)
    {
        __state = scatterScope;
        scatterScope = null;
        if (__state != null || activeStart == null || failed || __1 != null) return;
        try
        {
            scatterScope = activeStart.PrepareScatter(__instance, __0);
            Note($"active reserve tiles={scatterScope?.Tiles.Count ?? 0}");
        }
        catch (Exception error) { Note($"active reserve skip={error.GetType().Name}"); }
    }

    private static void FilterArtifactScatter(Filter __instance, Tile __0, ref bool __result)
    {
        var scope = scatterScope;
        if (!__result || scope == null || failed || activeStart != scope.Host) return;
        try
        {
            if (__0 == null || !scope.Tiles.Contains(__0.Pointer) || !Reserve.Vegetation(__instance.toggle?.Name) ||
                scope.Active == null || __0.gameObject.scene.handle != scope.Active.gameObject.scene.handle ||
                !__0.transform.IsChildOf(scope.Active.transform) || !scope.Host.Reservable(scope.Active)) return;
            __result = false;
            scope.Exclusions++;
        }
        catch (Exception) { scatterScope = null; }
    }

    private static void EndArtifactScatter(ScatterScope? __state)
    {
        var scope = scatterScope;
        scatterScope = __state;
        if (scope != null) Note($"active reserve filtered={scope.Exclusions} restored=true");
    }
}
#endif

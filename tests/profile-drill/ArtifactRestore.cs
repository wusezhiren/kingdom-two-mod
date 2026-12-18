#if PRIVATE_BLOCK_DRILL
using HarmonyLib;
using KingdomThreeIslands.Adapters;
using KingdomThreeIslands.Models;
using UnityEngine;
using Cache = Il2CppSystem.Collections.Generic.Dictionary<string, UnityEngine.GameObject>;
using Item = ItemOfPower.ItemType;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Core;

internal static partial class ProfileDrill
{
    private static void InstallArtifactRestore()
    {
#if THOR_REWARD_DRILL
        InstallThorReward();
#endif
        var create = AccessTools.DeclaredMethod(typeof(IslandSaveData), nameof(IslandSaveData.TryCreateOrFind),
            [typeof(IslandSaveData.ObjectData)]);
        if (create?.MetadataToken != 0x0600807B || !create.IsStatic || create.ReturnType != typeof(Persistent) ||
            Harmony.GetPatchInfo(create)?.Owners.Count > 0) throw new NotSupportedException();
        Hooks.Patch(create, prefix: new HarmonyMethod(typeof(ProfileDrill), nameof(BeforeArtifactCreate)),
            postfix: new HarmonyMethod(typeof(ProfileDrill), nameof(AfterArtifactCreate)),
            finalizer: new HarmonyMethod(typeof(ProfileDrill), nameof(EndArtifactCreate)));
    }

    private sealed record Binding(Cache Cache, string Key, GameObject Source, bool Hammer,
        ArtifactTemplateBinding<GameObject> Lease)
    {
        internal string? CargoKind => Key switch
        {
            ArtifactEvidence.MirrorPath => "mirror",
            ArtifactEvidence.StatuePath => "statue",
            _ => null
        };
        internal string Label => CargoKind == null ? "artifact" : "cargo";
        internal string Identity => CargoKind == null ? $"hammer={Hammer}" : $"kind={CargoKind}";
    }

    private sealed partial class ActiveStart
    {
        private FiveIslandArtifacts.Access[]? restoreAccess;
        private readonly int restoreThread = Environment.CurrentManagedThreadId;
        private bool RestoringFirst => placedArtifacts != null &&
            (Travel == null && restarting && fixture.Restore && ResumeLand == 0 && level == IntPtr.Zero && writes == 0 ||
             Travel is { Returning: true, Preview.Current: 1, Stage: "returning" });

        private void RequestArtifactAccess()
        {
            if (placedArtifacts == null || restoreAccess != null || !paired || !ioPassed ||
                activeStart != this || id == null || !FiveIslandResumeIdentity.Valid(id)) return;
            // The v35 file table can only be certified while the world is idle.
            // Pin the verified first row before TryPopObjectsToScene begins.
            if (restarting && Travel == null && level == IntPtr.Zero)
            {
                if (!IslandFileTable.MatchesV35(out _)) return;
                stage = "artifact-load-preflight";
                var first = Guard().campaigns[0];
                if (first.currentLand != ResumeLand || progressDigest == null ||
                    FiveIslandNativeProgress.Restore(new(1, 0, first.challengeId, (int)first.difficultyLevel,
                        first.currentLand, first.maxIslands), id, first.customChallengeSettingsString,
                        progressDigest) == null) throw new InvalidDataException();
                row = first.Pointer;
                Note("active artifact preflight first=true routes=true");
            }
            restoreAccess = [new(DlcType.NorseLands), new(DlcType.Egypt)];
            foreach (var access in restoreAccess) access.Request();
        }

        internal Binding? ResolveArtifact(IslandSaveData.ObjectData obj)
        {
            if (restoreThread != Environment.CurrentManagedThreadId || !RestoringFirst ||
                !IslandSaveData.poppingObjectsToScene || obj == null || placedArtifacts == null) return null;
            var cargo = ArtifactEvidence.IsCargo(obj.prefabPath);
            bool? identified = placedArtifacts.Identify(obj.prefabPath);
            if (!cargo && identified == null) return null;
            bool hammer = identified == true;
            if (!hammer && (cargo || obj.prefabPath == ArtifactEvidence.SitePath) && !placedArtifacts.Intact())
                throw new InvalidDataException();
            stage = "artifact-load-session";
            if (row == IntPtr.Zero || root == IntPtr.Zero) throw new InvalidDataException();
            var first = Guard().campaigns[0];
            stage = "artifact-load-options";
            if (id == null || !FiveIslandResumeIdentity.Valid(id) || first.currentLand != 0 ||
                Managers._Inst?.game?.currentLand != 0 || first.challengeId != 0 ||
                first.biomeIndex != BiomeHolder.OakAndBirchBiomeIndex || first.maxIslands != V.Count ||
                (int)first.difficultyLevel != id.Difficulty || NetworkBigBoss.IsOnline || NetworkBigBoss.IsClientPresent ||
                reader?.folder != fixture.Folder || writer?.folder != fixture.Scratch ||
                Filer.agent.Cast<Filer.DotNetAgent>().folder != originalFolder ||
                IslandSaveData.isSavingGame || CampaignSaveData.newReignForIslandPostLoss)
                throw new InvalidDataException();
            if (Travel == null)
            {
                stage = "artifact-load-identity";
                if (!fixture.Matches(GlobalSaveData._loaded) || progressDigest == null ||
                    FiveIslandNativeProgress.Restore(new(1, 0, 0, id.Difficulty, 0, V.Count), id,
                        first.customChallengeSettingsString, progressDigest) == null) throw new InvalidDataException();
            }
            else if (!SessionBound() || !Travel.IsReturningToFirst(first)) throw new InvalidDataException();
            stage = "artifact-load-dlc";
            if (restoreAccess is not [{ Status: 1 }, { Status: 1 }]) throw new InvalidDataException();
            stage = "artifact-load-island";
            var island = first._islands is { Count: > 0 } lands ? lands[0] : null;
            if (island == null || island.isNew || island.land != 0 ||
                island.objects is not { Count: > 0 } objects) throw new InvalidDataException();
            stage = "artifact-load-object";
            int matches = 0, ids = 0, paths = 0;
            foreach (var other in objects)
            {
                if (other.uniqueID == obj.uniqueID) ids++;
                if (other.prefabPath != obj.prefabPath) continue;
                paths++;
                if (cargo && other.localPosition.x != obj.localPosition.x) continue;
                if (other.Pointer != obj.Pointer) throw new InvalidDataException();
                matches++;
            }
            if (matches != 1 || ids != 1 || paths != (obj.prefabPath == ArtifactEvidence.MirrorPath ? 2 : 1))
                throw new InvalidDataException();
            stage = "artifact-load-template";
            Persistent source;
            if (!hammer && placedArtifacts.RaCargo != null)
            {
                var resource = obj.prefabPath switch
                {
                    ArtifactEvidence.SitePath => ArtifactEvidence.SitePath,
                    ArtifactEvidence.MirrorPath => ArtifactEvidence.MirrorPath,
                    ArtifactEvidence.StatuePath => ArtifactEvidence.StatuePath,
                    _ => throw new InvalidDataException()
                };
                source = Resources.Load<GameObject>(resource).GetComponents<Persistent>().Single();
                if (source.gameObject.scene.IsValid() || source.path != resource ||
                    source.mode != PersistMode.CreateObject || !source.persistObject) throw new InvalidDataException();
            }
            else source = FiveIslandArtifacts.FirstIslandTemplate(hammer);
            stage = "artifact-load-match";
            var item = hammer ? Item.ThorItem : Item.StaffOfRa;
            var state = first.GetRulerItemStatus(item).lockState;
            if (!placedArtifacts.Equipment((int)first.GetRulerItemStatus(Item.ThorItem).lockState,
                    (int)first.player1Appearance.rulerItem, (int)first.player2Appearance.rulerItem) ||
                placedArtifacts.Claimed && storedPuzzle is not { State: 2, HasPillars: true } ||
                state != first.itemOfPowerStatuses[(int)item].lockState ||
                (cargo ? placedArtifacts.FindCargo(obj.prefabPath, obj.localPosition.x) == null ||
                    string.IsNullOrWhiteSpace(obj.uniqueID) || !string.IsNullOrEmpty(obj.parentObject?.linkedObjectID) ||
                    obj.mode != PersistMode.CreateObject || (int)state != placedArtifacts.Ra.Lock :
                    !placedArtifacts.Matches(hammer, source.path, obj.prefabPath, obj.localPosition.x, (int)state,
                        obj.uniqueID, obj.parentObject?.linkedObjectID, obj.mode == PersistMode.CreateObject)))
                throw new InvalidDataException();
            stage = "artifact-load-cache";
            if (hammer)
            {
                restoredController = null;
#if THOR_REWARD_DRILL
                if (payment != null) throw new InvalidDataException();
                openHammer = null;
                Array.Clear(allowed);
#endif
            }
            var cache = IslandSaveData.cachedPrefabs ?? throw new InvalidDataException();
            return new(cache, source.path, source.gameObject, hammer,
                new(source.path, source.gameObject, key => cache.ContainsKey(key) ?
                    cache[key] ?? throw new InvalidDataException() : null, cache.Add, cache.Remove,
                    (a, b) => a.Pointer == b.Pointer));
        }
    }

    private static void BeforeArtifactCreate(IslandSaveData.ObjectData __0, out Binding? __state)
    {
        __state = null;
        if (failed || activeStart == null) return;
        try
        {
            var match = activeStart.ResolveArtifact(__0);
            if (match == null) return;
            match.Lease.Begin();
            __state = match;
            Note($"active {match.Label} create {match.Identity} cached={!match.Lease.Added} verified=true");
        }
        catch (Exception e) { failed = true; Note($"failed artifact load={e.GetType().Name} stage={stage}"); }
    }

    private static void AfterArtifactCreate(Persistent __result, Binding? __state)
    {
        if (__state == null) return;
        try
        {
            Note($"active {__state.Label} result found={__result != null} path={__result?.path == __state.Key} levelParent={__result?.transform.parent == Managers._Inst?._level?.transform}");
            if (__result == null || __result.path != __state.Key || __result.gameObject == __state.Source ||
                !__result.gameObject.scene.IsValid() || __result.gameObject.scene.handle != Managers._Inst?._level?.gameObject.scene.handle ||
                __result.transform.parent != Managers._Inst._level.transform ||
                (__state.Key switch
                {
                    ArtifactEvidence.SitePath => __result.GetComponent<PlayerCargoCollectionProject>() == null,
                    ArtifactEvidence.MirrorPath => __result.GetComponent<PlayerCargo>()?._cargoData?._cargoType != CargoType.MirrorOfRa,
                    ArtifactEvidence.StatuePath => __result.GetComponent<PlayerCargo>()?._cargoData?._cargoType != CargoType.StatueOfRa,
                    _ => __state.Hammer ? __result.GetComponent<ThorPuzzleController>() == null :
                        __result.GetComponent<ItemOfPowerReward>()?._rewardType != Item.StaffOfRa
                }))
                throw new InvalidDataException();
            foreach (var payment in __result.GetComponentsInChildren<Payable>(true)) payment.forceBlockPayment = true;
            Note($"active {__state.Label} created {__state.Identity} native=true");
        }
        catch (Exception e) { failed = true; Note($"failed artifact result={e.GetType().Name}"); }
    }

    private static void EndArtifactCreate(Binding? __state)
    {
        if (__state == null) return;
        try
        {
            __state.Lease.Dispose();
            if (IslandSaveData.cachedPrefabs?.Pointer != __state.Cache.Pointer)
                throw new InvalidDataException();
            Note($"active {__state.Label} cache restored=true");
        }
        catch (Exception e) { failed = true; Note($"failed artifact cleanup={e.GetType().Name}"); }
    }
}
#endif

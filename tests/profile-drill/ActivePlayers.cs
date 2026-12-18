#if PRIVATE_BLOCK_DRILL
using KingdomThreeIslands.Adapters;
using UnityEngine;

namespace KingdomThreeIslands.Core;

internal static partial class ProfileDrill
{
#if PROFILE_DRILL
    private static void WarmMiriam(PoolManager __instance)
    {
        if (failed || !paired || !ioPassed || activeStart?.CanWarm != true) return;
        try
        {
            if (!BiomeHolder.inst.IsBiomeEnabledForCampaign(BiomeHolder.DeadlandsBiomeIndex)) return;
            var rider = RiderData.Inst.GetRiderPrefab(MonarchType.Miriam);
            var ice = rider.GetComponentInChildren<Assets.Scripts.Rulers.MiriamRulerAbility>(true);
            bool ok = ice != null && FiveIslandPlayerEffects.Prewarm(FiveIslandPlayerEffects.IceSource(ice), __instance);
            Note($"active ice prewarm={ok} stage={FiveIslandPlayerEffects.Stage} ability={ice != null}");
        }
        catch (Exception) { Note($"active ice prewarm=false stage={FiveIslandPlayerEffects.Stage}"); }
    }
#endif
    private sealed partial class ActiveStart
    {
        private FiveIslandRulers? localRulers;
        private FiveIslandPlayer? playerSession;
#if PROFILE_DRILL
        internal bool CanWarm => id != null && step >= 3 && !NetworkBigBoss.IsOnline && !NetworkBigBoss.IsClientPresent &&
            Filer.agent?.Pointer == original && reader?.folder == fixture.Folder && writer?.folder == fixture.Scratch;
        private FiveIslandArtifactsHost? itemHosts;
#if RA_SITE_DRILL
        private FiveIslandRaSite? raSite;
        private static FiveIslandRaCargo GroundCargo(ArtifactEvidence.Cargo cargo) =>
            new(new(FiveIslandRaCargo.Kind.Ground, cargo.Left.Position),
                new(FiveIslandRaCargo.Kind.Ground, cargo.Right.Position),
                new(FiveIslandRaCargo.Kind.Ground, cargo.Statue.Position));

        // v4 cannot represent a carrier or a delivered item. Never export an
        // earlier ground layout as proof of a later cargo transaction.
        internal bool RaMovePending
        {
            get
            {
                if (raSite?.CheckpointBlocked == true) return true;
                if (placedArtifacts?.RaCargo is not { } cargo || Travel?.Current.Current != 1) return false;
                return raSite == null || playerSession != controls ||
                    !raSite.TryReadConfirmed(out var current) || current != GroundCargo(cargo);
            }
        }
        private void VerifyRa()
        {
            if (raSite != null || placedArtifacts?.RaCargo == null ||
                restoreAccess is not [{ Status: 1 }, { Status: 1 }] ||
                Travel is not { Pending: false, Current.Current: 1 } trip) return;
            var active = Managers._Inst._level;
            bool Verified() => !failed && activeStart == this && Travel == trip && !trip.Pending &&
                trip.Current.Current == 1 && trip.MatchesSession() && active != null && active.Pointer == level &&
                Managers._Inst._level == active && SessionBound() && restoreAccess is [{ Status: 1 }, { Status: 1 }];
            if (!Verified() || IslandSaveData.isSavingGame || IslandSaveData.poppingObjectsToScene ||
                Level.isGenerating || trace != null || writes != completedWrites) return;
            stage = "ra-bind";
            if (InspectArtifacts(level, false) != placedArtifacts) throw new InvalidDataException();
            var altar = active.GetComponentsInChildren<PlayerCargoCollectionProject>(true)
                .Single(c => c._quesTarget == QuestType.FreeRa).gameObject;
            var pieces = active.GetComponentsInChildren<PlayerCargo>(true).Where(c =>
                c._cargoData?._cargoType is CargoType.MirrorOfRa or CargoType.StatueOfRa)
                .Select(c => c.gameObject).ToArray();
            stage = "ra-cargo";
            var cargo = placedArtifacts.RaCargo;
            // A v4 receipt can only attest the original ground layout. Re-read
            // the complete scene even for a return using the same level pointer.
            raSite = FiveIslandRaSite.BindRestored(active, altar, pieces, GroundCargo(cargo), Verified);
            Note("active ra cargo verified=true ground=3 carried=0 delivered=0");
            Note("active ra bound=true mirrors=2 statue=1 rewardHidden=true");
        }
#endif
        private readonly int[] nextHost = new int[2];
        private readonly string?[] hostStatus = new string?[2];
        private void BindItems(Player p, int index, CampaignSaveData first)
        {
            if (itemHosts == null || placedArtifacts == null || restoreAccess is not [{ Status: 1 }, { Status: 1 }] ||
                Time.frameCount < nextHost[index] || p._activeRider == null || !p.hasCrown || !SessionBound()) return;
            nextHost[index] = Time.frameCount + 180;
            if (placedArtifacts.ThorPlayer == index + 1 && p.equippedItemOfPower == ItemOfPower.ItemType.None &&
                !RestoreThorPlayer(p, index, first)) return;
            if (p.equippedItemOfPower == ItemOfPower.ItemType.None && first.currentLand == 0)
            {
                bool hammer = itemHosts.Prepare(p, first, ItemOfPower.ItemType.ThorItem);
                var hammerStage = itemHosts.Stage;
                bool staff = itemHosts.Prepare(p, first, ItemOfPower.ItemType.StaffOfRa);
                var status = $"active items player={index + 1} hammer={hammer} stage={hammerStage} staff={staff} stage={itemHosts.Stage}";
                if (hostStatus[index] != status) Note(status);
                hostStatus[index] = status;
            }
            else if (p.equippedItemOfPower != ItemOfPower.ItemType.None)
            {
                bool bound = itemHosts.Observe(p, first);
                var status = $"active items player={index + 1} equipped={bound} stage={itemHosts.Stage}";
                if (hostStatus[index] != status) Note(status);
                hostStatus[index] = status;
            }
        }
        private int iceAttempts, iceCasts;
        private float iceStart, nextIce, deadlineBefore;
        private bool watchingIce;

        // Only the isolated automatic new-game run may request these two casts.
        // Do not synthesize input, shorten cooldowns or award anything.
        private void CheckMiriam(Player p)
        {
            if (!automatic || restarting || iceCasts >= 2 || Travel is not { Pending: false, Current.Current: 1 } ||
                controls?.Active != true || placedArtifacts == null || !SessionBound() ||
                !Application.isFocused || p.model != MonarchType.Miriam || p._activeRider == null ||
                Managers._Inst.kingdom.playerTwo is { isActiveAndEnabled: true }) return;
            var ability = p._activeRider.GetComponentsInChildren<Assets.Scripts.Rulers.MiriamRulerAbility>(false)
                .SingleOrDefault(a => a.player == p && a.isActiveAndEnabled);
            if (ability == null || ability.icePillar == null) return;
            var pool = Pool.GetPoolFromPrefabAsset(ability.icePillar);
            if (pool == null) return;
            var now = Time.timeSinceLevelLoad;
            if (now < nextIce) return;
            bool any = false, visible = false;
            foreach (var ice in pool._activeCache)
            {
                if (ice == null || !ice.activeInHierarchy) continue;
                any = true;
                visible |= ice.GetComponentsInChildren<Renderer>(false).Any(r => r.enabled && r.isVisible);
            }
            if (watchingIce)
            {
                if (visible && ability.nextActivationTime > deadlineBefore)
                {
                    watchingIce = false;
                    iceCasts++;
                    nextIce = Math.Max(now + 2f, ability.nextActivationTime + 2f);
                    Note($"active miriam verified={iceCasts} visible=true cooldown=true");
                }
                else if (now > iceStart + 9f)
                {
                    Note($"active miriam missing active={any} visible={visible} cooldown={ability.nextActivationTime > deadlineBefore}");
                    iceCasts = 3;
                }
                return;
            }
            if (any || now < ability.nextActivationTime || iceAttempts >= 12) return;
            iceAttempts++;
            deadlineBefore = ability.nextActivationTime;
            iceStart = now;
            watchingIce = controls.TryMiriamDrill(p);
            if (!watchingIce) nextIce = now + 1f;
            Note($"active miriam requested={watchingIce} attempt={iceAttempts}");
        }

#endif
        // ArmWaves replaces controls on every confirmed arrival, including a return
        // that reuses the same level pointer. Never carry a rider across that boundary.
        private void TickPlayers()
        {
            if (Travel is not { Pending: false } trip || trip.Current.Completed || controls == null ||
                failed || !Application.isFocused || IslandSaveData._currentlySavingIsland != null) return;
            if (playerSession != controls)
            {
                var input = playerSession = controls;
                var sceneLevel = level;
                var land = trip.Current.Current;
#if PROFILE_DRILL
                itemHosts?.Dispose();
#if RA_SITE_DRILL
                raSite?.Dispose();
                raSite = null;
#endif
                Array.Clear(nextHost);
                Array.Clear(hostStatus);
                itemHosts = new(trip.Current, () => !failed && activeStart == this && controls == input &&
                    Travel == trip && !trip.Pending && !trip.Current.Completed && trip.Current.Current == land &&
                    level == sceneLevel && Managers._Inst?._level?.Pointer == sceneLevel && trip.MatchesSession(),
                    dlc => restoreAccess is [{ Status: 1 }, { Status: 1 }] && dlc is DlcType.NorseLands or DlcType.Egypt);
#endif
                localRulers = new(trip.Current, () => !failed && activeStart == this &&
                    controls == input && Travel == trip && !trip.Pending && !trip.Current.Completed &&
                    trip.Current.Current == land && Managers._Inst?._level?.Pointer == sceneLevel &&
                    level == sceneLevel && trip.MatchesSession());
            }
            var current = Managers._Inst;
            if (current == null || current._level?.Pointer != level || localRulers == null) return;
            if (!controls.Active)
            {
                if (!controls.Activate()) return;
                Note("controls armed=true retry=true");
            }
            var first = Guard().campaigns[0];
            void Bind(Player p, int index)
            {
                if (p == null || !p.isActiveAndEnabled || !p.hasLocalAuthority || p.playerId != index ||
                    !current.game.IsPlayerControllable(p))
                {
                    localRulers.Forget(index);
#if PROFILE_DRILL
                    if (p == null || !p.isActiveAndEnabled) itemHosts?.Forget(index);
#endif
                    return;
                }
                localRulers.Observe(p, first, Note);
#if PROFILE_DRILL
                BindItems(p, index, first);
#endif
            }
            Bind(current.kingdom.playerOne, 0);
            Bind(current.kingdom.playerTwo, 1);
#if PROFILE_DRILL
            TickThorReward();
#if RA_SITE_DRILL
            VerifyRa();
#endif
            CheckMiriam(current.kingdom.playerOne);
#endif
        }
    }
}
#endif

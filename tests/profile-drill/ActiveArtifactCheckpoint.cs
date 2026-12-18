#if PRIVATE_BLOCK_DRILL
using UnityEngine;
using Object = UnityEngine.Object;
using Item = ItemOfPower.ItemType;

namespace KingdomThreeIslands.Core;

internal static partial class ProfileDrill
{
    private sealed partial class ActiveStart
    {
        private ArtifactEvidence? placedArtifacts;
        private ThorPuzzleEvidence? storedPuzzle = null;
        private IntPtr puzzleController;
        private ThorPuzzleController? restoredController;

        private static ThorPuzzleController ScenePuzzle(IntPtr expectedLevel)
        {
            var active = Managers._Inst?._level;
            if (active == null || active.Pointer != expectedLevel || Managers._Inst?.game?.currentLand != 0)
                throw new InvalidDataException();
            return Object.FindObjectsByType<ThorPuzzleController>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Single(c => c.gameObject.scene.handle == active.gameObject.scene.handle);
        }

        private void VerifyPuzzle(ThorPuzzleEvidence? expected, IntPtr destination)
        {
            stage = "thor-progress";
            if (!SessionBound() || expected?.HasPillars != true) throw new InvalidDataException();
            var controller = ScenePuzzle(destination);
            var actual = LivePuzzle(controller);
            if (expected.State != actual.State || !expected.SamePuzzle(actual)) throw new InvalidDataException();
            Note("active thor progress ordered=true range=true");
        }

        private static ThorPuzzleEvidence LivePuzzle(ThorPuzzleController controller)
        {
            var before = controller._State_k__BackingField;
            var pillars = controller.GetComponentsInChildren<ThorPuzzlePillar>(true);
            if (pillars.Length == 0 || pillars.Any(p => p.puzzleController != controller) ||
                pillars.Select(p => p.Pointer).Distinct().Count() != pillars.Length) throw new InvalidDataException();
            ThorPuzzleEvidence.Pillar[] Read() => pillars.Select(p =>
                new ThorPuzzleEvidence.Pillar(p.GetStateIndex(), p.pillarStates.Count)).ToArray();
            var scene = Read();
            var native = controller.RetrieveData().Cast<ThorPuzzleSaveData>();
            var signs = new List<int>();
            foreach (var p in native.pillarsData) signs.Add(p.CurrentSignIndex);
            var value = ThorPuzzleEvidence.Live(native.state, signs.ToArray());
            if (native.state != before || controller._State_k__BackingField != before || !Read().SequenceEqual(scene) ||
                !value.Matches(before, value.Signs, scene)) throw new InvalidDataException();
            return value;
        }

        private void CheckThorContinuity(ThorPuzzleEvidence? saved)
        {
            if (saved == null ? storedPuzzle != null : !saved.Follows(storedPuzzle))
                throw new InvalidDataException();
            if ((saved?.State == 2) != (placedArtifacts?.Claimed == true)) throw new InvalidDataException();
        }

        private static bool IsPuzzleControl(Payable p, ThorPuzzleController controller) =>
            p.TryCast<ThorPuzzlePillar>()?.puzzleController == controller ||
            p.TryCast<ThorPuzzleStatue>()?.puzzleController == controller;

        private void EnablePuzzle(IntPtr destination)
        {
            stage = "thor-controls";
            if (!SessionBound() || placedArtifacts == null) throw new InvalidDataException();
            var controller = ScenePuzzle(destination);
            if (placedArtifacts.Claimed)
            {
                if (controller._State_k__BackingField != 2 ||
                    controller.GetComponentsInChildren<Payable>(true).Any(p => !p.forceBlockPayment))
                    throw new InvalidDataException();
                puzzleController = controller.Pointer;
                return;
            }
            var keys = controller.GetComponentsInChildren<Payable>(true)
                .Where(p => IsPuzzleControl(p, controller)).ToArray();
            var pillars = controller.GetComponentsInChildren<ThorPuzzlePillar>(true);
            var statue = controller.GetComponentsInChildren<ThorPuzzleStatue>(true).Single();
            if (pillars.Length == 0 || keys.Length != pillars.Length + 1 || statue.puzzleController != controller ||
                pillars.Any(p => p.puzzleController != controller || p.pillarStates.Count == 0) ||
                controller.GetComponentsInChildren<ThorPuzzleHammer>(true).Single().puzzleController != controller ||
                keys.Any(p => !p.forceBlockPayment)) throw new InvalidDataException();
            puzzleController = controller.Pointer;
            foreach (var p in keys) p.forceBlockPayment = false;
            Note($"active thor controls native={keys.All(p => !p.forceBlockPayment)} rewardsBlocked=true");
        }

        // Capture at the original verified placement, before even a first departure
        // without a previous checkpoint can dispose the placement host.
        private void ObservePlacedArtifacts()
        {
            stage = "artifact-placement";
            if (placedArtifacts != null || artifacts?.Ready != true || !SessionBound())
                throw new InvalidDataException();
            placedArtifacts = InspectArtifacts(level, false);
            Note("active artifact pair observed=true paymentBlocked=true");
            EnablePuzzle(level);
        }

        private ArtifactEvidence InspectArtifacts(IntPtr expectedLevel, bool restoring)
        {
            var active = Managers._Inst?._level;
            if (active == null || active.Pointer != expectedLevel || expectedLevel == IntPtr.Zero ||
                Managers._Inst?.game?.currentLand != 0 || !SessionBound()) throw new InvalidDataException();
            int scene = active.gameObject.scene.handle;
            if (scene == 0 || UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle != scene)
                throw new InvalidDataException();
            var campaign = Guard().campaigns[0];
            stage = "artifact-status";
            if (campaign.currentLand != 0 || campaign.itemOfPowerStatuses == null ||
                campaign.itemOfPowerStatuses.Length <= (int)Item.StaffOfRa) throw new InvalidDataException();

            T[] Here<T>() where T : Component => Object.FindObjectsByType<T>(
                FindObjectsInactive.Include, FindObjectsSortMode.None).Where(c => c.gameObject.scene.handle == scene).ToArray();
            stage = "artifact-puzzle";
            var hammers = Here<ThorPuzzleController>();
            var rewards = Here<ItemOfPowerReward>();
            if (restoring && placedArtifacts is { } expected)
            {
                var sites = Here<Persistent>().Where(p => p.mode == PersistMode.CreateObject &&
                    !string.IsNullOrWhiteSpace(p.path)).ToArray();
                foreach (var (key, site) in new[] { ("thor", expected.Thor), ("ra", expected.Ra) })
                {
                    var matching = sites.Where(p => ArtifactEvidence.Observe(p.path,
                        p.transform.localPosition.x, site.Lock) == site).ToArray();
                    Note($"active artifact restore {key} matches={matching.Length} hammer={hammers.Length} rewards={rewards.Length} staff={rewards.Count(r => r._rewardType == Item.StaffOfRa)}");
                    if (matching.Length == 1)
                    {
                        var p = matching[0];
                        Note($"active artifact components {key} active={p.gameObject.activeInHierarchy} controller={p.GetComponent<ThorPuzzleController>() != null} reward={p.GetComponent<ItemOfPowerReward>() != null} payable={p.GetComponent<PayableComponent>() != null}");
                    }
                }
            }
            stage = "artifact-hammer";
            var hammer = hammers.Single();
            stage = "artifact-staff";
            var staff = rewards.Single(r => r._rewardType == Item.StaffOfRa);
            bool claimed = placedArtifacts?.Claimed == true;
            var pickups = hammer.GetComponentsInChildren<ThorPuzzleHammer>(true);
            if ((claimed ? hammer._State_k__BackingField != 2 : hammer._State_k__BackingField is not (0 or 1)) ||
                staff._collected || pickups.Length > 1 || !claimed && pickups.Length == 0 ||
                pickups.Any(h => h.puzzleController != hammer) ||
                staff.GetComponent<PayableComponent>() == null) throw new InvalidDataException();

            var payments = new List<Payable>();
            ArtifactEvidence.Site Observe(GameObject instance, Item item)
            {
                stage = "artifact-registration-" + item;
                var persistent = instance.GetComponents<Persistent>().Single();
                if (!instance.activeInHierarchy || persistent == null || persistent.mode != PersistMode.CreateObject ||
                    !persistent.persistObject || persistent.cachedPersistentParent != null ||
                    !IslandSaveData.registeredPersistents.Contains(persistent))
                {
                    Note($"active artifact registration create={persistent?.mode == PersistMode.CreateObject} persistent={persistent?.persistObject} parent={persistent?.cachedPersistentParent != null} registered={persistent != null && IslandSaveData.registeredPersistents.Contains(persistent)}");
                    throw new InvalidDataException();
                }
                stage = "artifact-state-" + item;
                var payables = instance.GetComponentsInChildren<Payable>(true);
                if (payables.Length == 0 || payables.Any(p => p == null || p.gameObject.scene.handle != scene))
                    throw new InvalidDataException();
                payments.AddRange(payables);
                var state = campaign.itemOfPowerStatuses[(int)item].lockState;
                if (campaign.GetRulerItemStatus(item).lockState != state) throw new InvalidDataException();
                return ArtifactEvidence.Observe(persistent.path, instance.transform.localPosition.x, (int)state);
            }
            GameObject ra = staff.gameObject;
            ArtifactEvidence.Cargo? cargoProof = null;
#if RA_SITE_DRILL
            stage = "ra-project";
            var project = Here<PlayerCargoCollectionProject>().Single(p => p._quesTarget == QuestType.FreeRa);
            ra = project.gameObject;
            if (!staff.transform.IsChildOf(ra.transform) || staff.gameObject.activeSelf || project.IsPlaced ||
                project._collectors.Count != 3 || Enumerable.Range(0, 3).Any(i => project._collectors[i].IsPlaced))
                throw new InvalidDataException();
            var cargo = Here<PlayerCargo>().Where(c => c._cargoData?._cargoType is
                CargoType.MirrorOfRa or CargoType.StatueOfRa).OrderBy(c => c.transform.localPosition.x).ToArray();
            if (placedArtifacts == null && (artifacts == null ||
                !artifacts.TryRaPlacement(out var altar, out var placed) || altar != ra ||
                !placed.Select(c => c.Pointer).ToHashSet().SetEquals(cargo.Select(c => c.gameObject.Pointer))))
                throw new InvalidDataException();
            var mirrors = cargo.Where(c => c._cargoData._cargoType == CargoType.MirrorOfRa).ToArray();
            if (mirrors.Length != 2 || cargo.Length != 3) throw new InvalidDataException();
            ArtifactEvidence.Site ReadPiece(PlayerCargo piece)
            {
                if (piece.transform.parent != active.transform) throw new InvalidDataException();
                return Observe(piece.gameObject, Item.StaffOfRa) with { Lock = 0 };
            }
            cargoProof = new(ReadPiece(mirrors[0]), ReadPiece(mirrors[1]),
                ReadPiece(cargo.Single(c => c._cargoData._cargoType == CargoType.StatueOfRa)));
#endif
            var observedPair = new ArtifactEvidence(Observe(hammer.gameObject, Item.ThorItem),
                Observe(ra, Item.StaffOfRa), placedArtifacts?.ThorPlayer, cargoProof);
            stage = "artifact-compare";
            if (cargoProof != null && !observedPair.Intact() ||
                !observedPair.Equipment(observedPair.Thor.Lock, (int)campaign.player1Appearance.rulerItem,
                    (int)campaign.player2Appearance.rulerItem) ||
                observedPair.Thor.PrefabHash == observedPair.Ra.PrefabHash ||
                observedPair.Thor.Position == observedPair.Ra.Position ||
                placedArtifacts != null && observedPair != placedArtifacts || !SessionBound() ||
                Managers._Inst?._level != active) throw new InvalidDataException();
            // Never trust a saved path to select a payable. Both unique native
            // scene objects must already match the authenticated placement pair.
            if (restoring && placedArtifacts != null)
                foreach (var payable in payments)
                    if (!payable.forceBlockPayment) payable.forceBlockPayment = true;
            if (payments.Any(p => !p.forceBlockPayment && (claimed || puzzleController != hammer.Pointer ||
                !IsPuzzleControl(p, hammer)
#if THOR_REWARD_DRILL
                && !IsOpenHammer(p)
#endif
                ))) throw new InvalidDataException();
            return observedPair;
        }

        private bool CheckArtifactReturn(int land, IntPtr destination)
        {
            if (land != 0 || placedArtifacts == null) return true;
            stage = "artifact-restore";
            var controller = ScenePuzzle(destination);
            // Arrival can be polled repeatedly before the game becomes playable.
            // Do not re-block and re-enable controls on every poll.
            if (restoredController != null && restoredController == controller)
            {
                if (puzzleController != controller.Pointer || InspectArtifacts(destination, false) != placedArtifacts)
                    return false;
                if (placedArtifacts.Claimed || storedPuzzle?.HasPillars == true && level == destination)
                    VerifyPuzzle(storedPuzzle, destination);
                return true;
            }
            if (InspectArtifacts(destination, true) != placedArtifacts) return false;
            if (placedArtifacts.Claimed || storedPuzzle?.HasPillars == true && level == destination)
                VerifyPuzzle(storedPuzzle, destination);
            Note("active artifact pair restored=true paymentBlocked=true");
            EnablePuzzle(destination);
            restoredController = controller;
            return true;
        }

        private void CheckArtifactCapture(int land)
        {
#if RA_SITE_DRILL && PROFILE_DRILL
            if (RaMovePending) throw new InvalidDataException();
#endif
#if PROFILE_DRILL
            if (ThorClaimPending || placedArtifacts?.Claimed == true && !ThorEquipped())
            {
                var p = placedArtifacts?.ThorPlayer == 2 ? Managers._Inst.kingdom.playerTwo : Managers._Inst.kingdom.playerOne;
                var first = Guard().campaigns[0];
                Note($"active thor capture pending={ThorClaimPending} player={p != null} local={p?.hasLocalAuthority} active={p?.isActiveAndEnabled} crown={p?.hasCrown} item={p?.equippedItemOfPower == Item.ThorItem} rider={p != null && RulerMatchesSelection(p, first, p.playerId)} owner={placedArtifacts?.OwnerRecorded((int)first.player1Appearance.rulerItem, (int)first.player2Appearance.rulerItem)}");
                throw new InvalidDataException();
            }
#endif
            stage = "artifact-level";
            if (land != 0) return;
            if (placedArtifacts != null)
            {
                if (InspectArtifacts(level, false) != placedArtifacts) throw new InvalidDataException();
            }
            else if (artifacts is { Ready: true } or { Failed: false, Stage: "activation" })
                throw new InvalidDataException();
        }
    }
}
#endif

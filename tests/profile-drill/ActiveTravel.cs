#if PRIVATE_BLOCK_DRILL
using KingdomThreeIslands.Adapters;
using KingdomThreeIslands.Models;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Core;

internal static partial class ProfileDrill
{
    private static void RejectTrip(string reason)
    {
        failed = true;
        Note($"failed travel={reason} stage={activeStart?.Travel?.Stage}");
        activeStart?.Travel?.Cancel();
    }

    internal static void TravelPopped(IslandSaveData island, bool success)
    {
        if (!failed && activeStart?.Travel is { Preview: not null } trip &&
            !trip.ObservePop(island, success)) RejectTrip("pop");
    }

    internal static void TravelLoaded(Level level, bool fromSave)
    {
        if (!failed && activeStart?.Travel is { Preview: not null } trip &&
            !trip.Loaded(level, fromSave)) RejectTrip("loaded");
    }

    private sealed partial class ActiveStart
    {
        internal FiveIslandTravel? Travel;
        private FiveIslandWaves? waves;
        private FiveIslandPlayer? controls;
        private FiveIslandChests? destinationChests;
        private string[]? islandFiles;

        private bool AllowedLand(int land) => land is >= 0 and < V.Count &&
            (land == (Travel?.Current.Current - 1 ?? ResumeLand) || land == Travel?.Preview?.Current - 1);

        // File calls can come from a worker thread. Use only the verified immutable table,
        // never walk Unity objects off-thread. The receiver remains the private writer.
        internal bool AcceptsIslandFile(string filename)
        {
            var names = Volatile.Read(ref islandFiles);
            return names != null && names.Contains(filename, StringComparer.Ordinal);
        }

        private bool SessionBound()
        {
            var item = Guard().campaigns[0];
            return id != null && item.Pointer == row && row != IntPtr.Zero &&
                (int)item.difficultyLevel == id.Difficulty && item.biomeIndex == BiomeHolder.OakAndBirchBiomeIndex &&
                item.maxIslands == V.Count && reader?.folder == fixture.Folder && writer?.folder == fixture.Scratch &&
                Filer.agent.Cast<Filer.DotNetAgent>().folder == originalFolder &&
                !NetworkBigBoss.IsOnline && !NetworkBigBoss.IsClientPresent;
        }

        private void EnableTravel()
        {
            stage = "travel-bind";
            if (voyage == null || id == null || !SessionBound() || Travel != null)
            {
                var item = Guard().campaigns[0];
                Note($"travel guard identity={id != null && item.Pointer == row && row != IntPtr.Zero} options={(int)item.difficultyLevel == id?.Difficulty && item.biomeIndex == BiomeHolder.OakAndBirchBiomeIndex} size={item.maxIslands == V.Count} folders={reader?.folder == fixture.Folder && writer?.folder == fixture.Scratch && Filer.agent.Cast<Filer.DotNetAgent>().folder == originalFolder} local={!NetworkBigBoss.IsOnline && !NetworkBigBoss.IsClientPresent} duplicate={Travel != null}");
                throw new InvalidDataException();
            }
            stage = "travel-init";
            Travel = new(id, voyage, SessionBound, fresh: !restarting);
            stage = "travel-digest";
            if (progressDigest == null || !Travel.Digest.SequenceEqual(progressDigest))
                throw new InvalidDataException();
            if (voyage.Completed) return;
            stage = "travel-activate";
            Note($"travel authenticated={Travel.MatchesSession()} clockPositive={Guard().campaigns[0].playTimeDays > 0}");
            ArmWaves();
            TickPlayers();
        }

        private void ArmWaves()
        {
            waves?.Dispose();
            controls?.Dispose();
            if (Travel == null || voyage == null || id == null) throw new InvalidDataException();
            var place = level;
            var land = voyage.Current - 1;
            controls = new(voyage, () => !failed && !Travel.Pending && !Travel.Current.Completed &&
                Managers._Inst?._level?.Pointer == place && Travel.MatchesSession() && SessionBound(), Note);
            Note($"controls armed={controls.Activate()} island={land + 1}");
            waves = new(voyage, () => !failed && !Travel.Pending && SessionBound() &&
                Managers._Inst?._level?.Pointer == place && Guard().campaigns[0].currentLand == land &&
                FiveIslandNativeProgress.Restore(new(1, 0, 0, id.Difficulty, land, V.Count), id,
                    Guard().campaigns[0].customChallengeSettingsString, Travel.Digest) != null, Note);
            var armedWaves = waves.Activate();
            Note($"waves armed={armedWaves} island={land + 1} stage={waves.Stage}");
        }

        private void PrepareDestination(Level active, ref LevelConfig config)
        {
            stage = "travel-generate";
            if (Travel?.Preview is not { } target || Travel.Returning || !SessionBound() ||
                Guard().campaigns[0].currentLand != target.Current - 1) throw new InvalidDataException();
            destinationChests = new(target, () => Travel.Preview == target && SessionBound() &&
                Guard().campaigns[0].currentLand == target.Current - 1);
            if (!destinationChests.TryArm(active, config) || !Travel.Prepare(active, ref config))
                throw new InvalidDataException();
        }

        private void TryArrive(Level destination)
        {
            if (Travel?.Preview == null || Travel.Stage != "loaded" ||
                !Managers._Inst.game.IsPlayerControllable(Managers._Inst.kingdom.playerOne)) return;
            stage = "travel-arrive";
            bool returning = Travel.Returning;
            int land = Travel.Preview.Current - 1;
            var restored = Travel.ReturnGems;
            if (returning)
            {
                var next = checkpointGems.ToArray();
                next[land] = restored;
                if (!NoRefill(checkpointGems, next) || !SceneGems(land, restored, destination.Pointer))
                {
                    RejectTrip("return-chests");
                    return;
                }
            }
            else if (destinationChests?.CheckVisible(destination) != true)
                throw new InvalidDataException();
            if (!Travel.Arrive(destination))
            {
                if (Travel.Preview == null) RejectTrip("arrival");
                return;
            }
            artifacts?.Dispose();
            artifacts = null;
            chests = destinationChests;
            destinationChests = null;
            Generation = null;
            voyage = Travel.Current;
            progressDigest = Travel.Digest;
            level = destination.Pointer;
            ResumeTravelSaves(voyage.Current - 1);
            if (returning) checkpointGems[land] = restored;
            if (!returning)
            {
                placementWrites = writes;
                artifactStage = "";
                var arrived = voyage;
                artifacts = new(arrived, () => Travel.Current == arrived && Travel.MatchesSession() &&
                    Managers._Inst?._level == destination && chests?.Accepted == true && writes == placementWrites);
            }
            ArmWaves();
            Note($"travel arrived island={voyage.Current} unique={voyage.VisitedCount} return={returning}");
        }
    }
}
#endif

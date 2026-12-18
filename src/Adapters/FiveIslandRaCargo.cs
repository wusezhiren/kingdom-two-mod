using System.Diagnostics.CodeAnalysis;
using UnityEngine;
using UnityEngine.SceneManagement;
using Project = PlayerCargoCollectionProject;

namespace KingdomThreeIslands.Adapters;

// Both mirrors use the same PlayerCargoData. Native carriers do not retain a
// mirror's spawn point. Sort by current location, never invent a permanent ID.
internal sealed record FiveIslandRaCargo(FiveIslandRaCargo.Place First, FiveIslandRaCargo.Place Second,
    FiveIslandRaCargo.Place Statue)
{
    internal enum Kind { Ground = 1, Carried, Delivered }
    internal readonly record struct Place(Kind Kind, int Value) : IComparable<Place>
    {
        internal static Place Ground(float x) => new(Kind.Ground, BitConverter.SingleToInt32Bits(x));
        internal static Place Carried(int playerNumber) => new(Kind.Carried, playerNumber);
        internal static Place Delivered(int persistentId) => new(Kind.Delivered, persistentId);
        private float X => BitConverter.Int32BitsToSingle(Value);
        internal bool Valid(bool statue) => Kind switch
        {
            Kind.Ground => float.IsFinite(X),
            Kind.Carried => Value is 1 or 2,
            Kind.Delivered => statue ? Value == 3 : Value is 1 or 2,
            _ => false
        };
        public int CompareTo(Place other) => Kind != other.Kind ? Kind.CompareTo(other.Kind) :
            Kind == Kind.Ground ? X.CompareTo(other.X) : Value.CompareTo(other.Value);
    }

    internal bool Valid => First.Valid(false) && Second.Valid(false) && Statue.Valid(true) &&
        First.CompareTo(Second) < 0 && First.CompareTo(Statue) != 0 && Second.CompareTo(Statue) != 0;
    internal bool AllDelivered => Valid && First.Kind == Kind.Delivered && Statue.Kind == Kind.Delivered;

    private static FiveIslandRaCargo Ordered(Place a, Place b, Place statue) =>
        a.CompareTo(b) < 0 ? new(a, b, statue) : new(b, a, statue);

    // The host supplies the *observed* source and destination from one native
    // pickup, drop or delivery. Refuse unrelated movement in the same interval.
    internal bool AllowsMove(FiveIslandRaCargo? after, CargoType type, Place from, Place to)
    {
        if (!Valid || after?.Valid != true || (from.Kind, to.Kind) is not
            ((Kind.Ground, Kind.Carried) or (Kind.Carried, Kind.Ground or Kind.Delivered))) return false;
        if (type == CargoType.StatueOfRa) return from == Statue && after == (this with { Statue = to });
        if (type != CargoType.MirrorOfRa || from != First && from != Second) return false;
        return after == Ordered(from == First ? Second : First, to, Statue);
    }

    private const string Root = "Prefabs/Buildings and Interactive/egypt/Quests/RaLand/";
    private const string MirrorPath = Root + "MirrorOfRaObject", StatuePath = Root + "StatueOfRaObject";
    private const string SitePath = Root + "RaSiteObject";
    private static bool Relevant(CargoType? type) => type is CargoType.MirrorOfRa or CargoType.StatueOfRa;

    // Main thread only. The host must authenticate this exact site, the five-
    // island session, Egypt entitlement and the save barrier on both calls.
    internal static bool TryRead(Level level, Project project, Func<bool> verified,
        [NotNullWhen(true)] out FiveIslandRaCargo? state) =>
        Observe(level, project, verified, () =>
        {
            var scene = level.gameObject.scene.handle;
            T[] Here<T>() where T : Component => UnityEngine.Object.FindObjectsByType<T>(
                FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(c => c.gameObject.scene.handle == scene).ToArray();
            return new SceneItems(Here<Project>(), Here<PlayerCargoCollector>(), Here<PlayerCargo>(),
                Here<Persistent>(), c => c.transform.localPosition.x);
        }, out state);

    internal sealed record SceneItems(Project[] Projects, PlayerCargoCollector[] Collectors,
        PlayerCargo[] Cargo, Persistent[] Persistent, Func<PlayerCargo, float> LocalX);

    internal static bool Observe(Level level, Project project, Func<bool> verified, Func<SceneItems> scan,
        [NotNullWhen(true)] out FiveIslandRaCargo? state)
    {
        state = null;
        try
        {
            if (!verified()) return false;
            var global = GlobalSaveData._loaded;
            var first = global.campaigns[0];
            int scene = level.gameObject.scene.handle;
            bool Here() => scene != 0 && SceneManager.GetActiveScene().handle == scene &&
                level != null && level.isActiveAndEnabled && level.gameObject.scene.handle == scene &&
                Managers._Inst._level == level && Managers._Inst.game.currentLand == 0 &&
                !Level.isGenerating && !IslandSaveData.poppingObjectsToScene && !IslandSaveData.isSavingGame &&
                !NetworkBigBoss.IsOnline && !NetworkBigBoss.IsClientPresent && global.Pointer != IntPtr.Zero &&
                GlobalSaveData._loaded.Pointer == global.Pointer && global._currentCampaign == 0 &&
                global._currentChallenge == 0 && global.campaigns.Count == 10 && first.Pointer != IntPtr.Zero &&
                first.Pointer == global.campaigns[0].Pointer && global.TryGetCampaign(0, 0, out var row) &&
                row.Pointer == first.Pointer && first.currentLand == 0 && first.challengeId == 0 && first.maxIslands == 5 &&
                first.biomeIndex == BiomeHolder.OakAndBirchBiomeIndex &&
                !CampaignSaveData.newReignForIslandPostLoss && !ProgramDirector.reloadingAfterLoadFailure &&
                !Enumerable.Range(1, 9).Any(i => global.campaigns[i]?.Pointer == first.Pointer);
            if (!Here() || project == null || !project.isActiveAndEnabled || project._collectors.Count != 3 ||
                project._completionType != Project.CollectionCompletionType.Quest || project._gotoQuestStage != 1 ||
                project._completeQuest || project._quesTarget != QuestType.FreeRa) return false;

            var items = scan();
            var roots = items.Persistent.Where(p => p.path is MirrorPath or StatuePath or SitePath)
                .ToDictionary(p => p.Pointer);
            bool Rooted(GameObject obj, string path)
            {
                var p = obj.GetComponents<Persistent>().Single();
                return obj.scene.handle == scene && obj.activeInHierarchy && obj.transform.parent == level.transform &&
                    p.path == path && p.persistObject && p.mode == PersistMode.CreateObject &&
                    p.cachedPersistentParent == null && IslandSaveData.registeredPersistents.Contains(p) &&
                    roots.Remove(p.Pointer);
            }
            if (items.Projects.Single(p => p._quesTarget == QuestType.FreeRa) != project ||
                !Rooted(project.gameObject, SitePath)) return false;
            var slots = items.Collectors.Where(s => Relevant(s._expectedCargo?._cargoType)).ToDictionary(s => s.Pointer);
            var mirrors = new List<Place>(2);
            var statues = new List<Place>(1);
            var mirror = project._collectors[0]._expectedCargo;
            var statue = project._collectors[2]._expectedCargo;
            // Build 27444405. Resource IDs are distinct from the CargoType enum.
            if (mirror._cargoType != CargoType.MirrorOfRa || statue._cargoType != CargoType.StatueOfRa ||
                mirror.ID != 12 || statue.ID != 11 || mirror._usesVariants || statue._usesVariants) return false;
            for (int i = 0; i < 3; i++)
            {
                var slot = project._collectors[i];
                if (!slots.Remove(slot.Pointer) || !slot.transform.IsChildOf(project.transform) ||
                    slot.gameObject.scene.handle != scene || slot._expectedCargo != (i == 2 ? statue : mirror) ||
                    slot.gameObject.GetComponents<PersistentId>().Single()._persistentId != i + 1) return false;
                if (slot.IsPlaced) (i == 2 ? statues : mirrors).Add(Place.Delivered(i + 1));
            }
            if (slots.Count != 0 || project.IsPlaced != (mirrors.Count + statues.Count == 3)) return false;
            foreach (var piece in items.Cargo)
            {
                var data = piece._cargoData;
                if (!Relevant(data?._cargoType)) continue;
                bool isMirror = data == mirror;
                if (!isMirror && data != statue || !piece.isActiveAndEnabled ||
                    !Rooted(piece.gameObject, isMirror ? MirrorPath : StatuePath)) return false;
                (isMirror ? mirrors : statues).Add(Place.Ground(items.LocalX(piece)));
            }
            if (roots.Count != 0) return false;
            var kingdom = Managers._Inst.kingdom;
            for (int i = 0; i < 2; i++)
            {
                var player = i == 0 ? kingdom.playerOne : kingdom.playerTwo;
                if (player == null) continue;
                var carrier = player.CargoCarrier;
                if (carrier == null)
                {
                    if (player.isActiveAndEnabled) return false;
                    continue;
                }
                var held = carrier.CargoData;
                if (carrier.IsCarryingCargo != (held != null)) return false;
                if (!Relevant(held?._cargoType)) continue;
                if (!player.isActiveAndEnabled || !player.hasLocalAuthority || player.playerId != i ||
                    player.gameObject.scene.handle != scene || held != mirror && held != statue ||
                    carrier.CarryingCargoID != held.ID || carrier.CarryingCargoType != held._cargoType) return false;
                (held == mirror ? mirrors : statues).Add(Place.Carried(i + 1));
            }
            if (mirrors.Count != 2 || statues.Count != 1) return false;
            var result = Ordered(mirrors[0], mirrors[1], statues[0]);
            if (!result.Valid || !verified() || !Here()) return false;
            state = result;
            return true;
        }
        catch (Exception) { return false; }
    }
}

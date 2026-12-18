using KingdomThreeIslands.Adapters;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;
using UnityEngine;

namespace KingdomThreeIslands.Adapters
{
    internal sealed class FiveIslandPlayer
    {
        internal bool Active;
        internal bool Activate() => Active = true;
    }
}

namespace KingdomThreeIslands.Core
{
    internal static partial class ProfileDrill
    {
        private static ActiveStart? activeStart;
        private static bool failed;
        private static readonly List<string> notes = [];
        private static void Note(string text) => notes.Add(text);

        private sealed class Trip(V voyage)
        {
            internal V Current = voyage;
            internal bool Valid = true, Pending;
            internal bool MatchesSession() => Valid;
        }

        private sealed partial class ActiveStart
        {
            internal Trip? Travel;
            internal FiveIslandPlayer controls = new();
            internal IntPtr level = Managers._Inst._level.Pointer;
            private GlobalSaveData Guard() => GlobalSaveData._loaded;
            internal void Tick() { Time.frameCount++; TickPlayers(); }
        }

        internal static int TestHost(V fresh)
        {
            int tests = 0;
            void Check(bool success, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
            {
                if (!success) throw new InvalidOperationException($"Host test failed line {line}");
                tests++;
            }
            var world = Managers._Inst = new();
            var first = (GlobalSaveData._loaded = new()).campaigns[0];
            var trip = new Trip(fresh);
            var run = activeStart = new() { Travel = trip };
            var p1 = world.kingdom.playerOne;
            var p2 = world.kingdom.playerTwo;
            p2.isActiveAndEnabled = false;
            run.Tick();
            Check(run.controls.Active && p1.model == MonarchType.Miriam && p2.model == MonarchType.King);
            int count = notes.Count;
            for (int i = 0; i < 100; i++) run.Tick();
            Check(notes.Count == count);
            p2.isActiveAndEnabled = true;
            run.Tick();
            Check(p2.model == MonarchType.Miriam && p2._activeRider.skill.player == p2);
            first.player2Appearance = new(MonarchType.Alfred);
            first.status = new(Player.LockState.Locked);
            run.Tick();
            for (int i = 0; i < 100; i++) run.Tick();
            Check(p2.model == MonarchType.Miriam);
            first.status = new(Player.LockState.Unlocked);
            run.Tick();
            Check(p2.model == MonarchType.Alfred && p1.model == MonarchType.Miriam);
            trip.Pending = true;
            first.player1Appearance = new(MonarchType.Gebel);
            run.Tick();
            Check(p1.model == MonarchType.Miriam);
            trip.Pending = false;
            trip.Current = fresh.Sail(fresh.Capture().Owner, 1, 2, true, V.Outcome.Arrived);
            first.currentLand = world.game.currentLand = 1;
            run.controls = new();
            trip.Valid = false;
            for (int i = 0; i < 100; i++) run.Tick();
            Check(p1.model == MonarchType.Miriam);
            trip.Valid = true;
            run.Tick();
            Check(p1.model == MonarchType.Gebel);
            p1 = world.kingdom.playerOne = new();
            first.player1Appearance = new(MonarchType.Queen);
            run.Tick();
            Check(p1.model == MonarchType.Miriam);
            first.player1Appearance = new(MonarchType.Unknown);
            p1 = world.kingdom.playerOne = new();
            run.Tick();
            Check(p1.model == MonarchType.King);
            first.player1Appearance = new(MonarchType.Gebel);
            failed = true;
            run.Tick();
            Check(p1.model == MonarchType.King);
            return tests;
        }
    }
}

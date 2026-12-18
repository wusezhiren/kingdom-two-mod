using UnityEngine;
namespace KingdomThreeIslands.Core;

internal static partial class ProfileDrill
{
    internal static void Main() => ActiveStart.Test();
    private sealed partial class ActiveStart
    {
        internal static void Test()
        {
            int checks = 0;
            void Check(bool value)
            {
                if (!value) throw new InvalidDataException($"Failed assertion {checks + 1}");
                checks++;
            }
            void Tick(float now)
            {
                Time.frameCount++;
                Time.timeSinceLevelLoad = now;
                activeStart!.TickThorCastTest();
            }
            var p = Managers._Inst.kingdom.playerOne;
            var pool = Pool.instance._activeCache;
            var hammer = p.host.CurrentItem;
            ActiveStart Start()
            {
                messages.Clear();
                pool.Clear();
                hammer.remaining = 0;
                activeStart = new() { tester = p };
                activeStart.verifiedControls = activeStart.controls;
                Tick(0);
                return activeStart;
            }
            var run = Start();
            Check(!TestThorKey(p));
            pool.Add(new());
            Tick(3);
            Check(!TestThorKey(p));
            pool.Clear();
            Tick(4);
            Check(!TestThorKey(new Player()));
            Check(TestThorKey(p) && !TestThorKey(p));
            run.controls.Requests++;
            hammer.remaining = 8;
            Tick(5);
            Check(run.castCount == 0);
            pool.Add(new() { r = new() { isVisible = false } });
            hammer.remaining = 7;
            Tick(6);
            Check(run.castCount == 0);
            pool[0].r.isVisible = true;
            hammer.remaining = 6;
            Tick(7);
            Check(run.castCount == 1);
            pool.Clear();
            Tick(12);
            Check(!TestThorKey(p));
            Tick(13);
            Check(!TestThorKey(p));
            hammer.remaining = 0;
            p.host.nextActivationTime = 15;
            Tick(14);
            Check(!TestThorKey(p));
            Tick(15);
            Check(TestThorKey(p));
            pool.Add(new());
            run.controls.Requests++;
            hammer.remaining = 8;
            Tick(16);
            Check(messages.Last().Contains("PASS") && run.castDone && run.castCount == 2);
            Tick(30);
            Check(!TestThorKey(p));
            p.host.nextActivationTime = 0;

            foreach (Action<ActiveStart> change in new Action<ActiveStart>[] {
                s => s.automatic = false, s => s.restarting = true, s => s.thorVerified = false,
                s => s.testStopped = true, s => s.placedArtifacts = (true, 2), s => s.Travel.Pending = true,
                s => s.controls = new(), s => s.payment = new(), s => s.tester = new Player()
            })
            {
                run = Start();
                Tick(3);
                change(run);
                Check(!TestThorKey(p));
            }
            run = Start();
            Tick(3);
            Check(TestThorKey(p));
            Tick(5);
            Check(run.castDone && messages.Last().Contains("input-count"));
            run = Start();
            Tick(3);
            Check(TestThorKey(p));
            run.controls.Requests++;
            pool.Add(new());
            Tick(19);
            Check(run.castDone && messages.Last().Contains("missing-effect-or-cooldown"));
            Console.WriteLine($"Thor cast driver PASS ({checks} assertions)");
        }
    }
}

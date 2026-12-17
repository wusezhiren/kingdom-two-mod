using KingdomThreeIslands.Models;
using KingdomThreeIslands.Presenters;
using static KingdomThreeIslands.Models.FirstSlotBackupCoverage;
using static KingdomThreeIslands.Models.FirstSlotWritePolicy;

// 只在 scale.mjs 创建的私有临时副本运行，不接收游戏路径。
internal static class SnapshotDrill
{
    internal static async Task<int> Run(string[] args)
    {
        try
        {
            if (args.Length != 5 || !Guid.TryParseExact(args[1], "N", out var run) || run == Guid.Empty ||
                args[2] is not ("0" or "1" or "2" or "3" or "4")) return 1;
            int difficulty = args[2][0] - '0';
            var entryHash = Convert.FromHexString(args[3]);
            var fileHash = Convert.FromHexString(args[4]);
            if (entryHash.Length != 32 || fileHash.Length != 32) return 1;
            string dir = Path.Combine(Path.GetTempPath(), "kti-backup-" + run.ToString("N"));
            if (args[0] == "resume") return CampaignDrill.Resume(dir, run, difficulty, entryHash, fileHash);
            if (args[0] is not ("campaign" or "voyage" or "lost-receipt" or "skip-write" or "reselect")) return 1;
            var flow = new FiveIslandEntryFlow();
            flow.SetHome(new IntPtr(42), new IntPtr(7), true, true);
            flow.HandleLauncherKeys(true, false, false, false);
            for (int n = 0; n < Math.Abs(difficulty - 2); n++)
                flow.HandleLauncherKeys(false, false, difficulty < 2, difficulty > 2);
            var frozen = flow.CurrentChoice;
            if (frozen == null || frozen.Difficulty != difficulty) return 1;
            string source = Path.Combine(dir, "source"), parent = Path.Combine(dir, "archive");
            const string context = "offline-scale", global = "global-v35";
            // 只接受首项岛屿全部内嵌的普通存档，不能漏备任何独立岛文件。
            var sides = FirstSlotFileBackup.ObserveSides(source, 0);
            if (sides.Present != 0) return 1;
            var original = new Snapshot(args[3], sides.Digest);
            CampaignDrill? transaction = null;
            FirstSlotSession session = null!;
            session = FirstSlotSession.Simulate(nonce =>
            {
                if (args[0] == "reselect" && transaction!.HasBackup)
                {
                    flow.HandleLauncherKeys(false, false, difficulty == 4, difficulty != 4);
                    flow.HandleLauncherKeys(false, false, difficulty != 4, difficulty == 4);
                }
                return Task.FromResult(flow.CurrentChoice == frozen ? transaction!.Review(Observe(nonce), nonce) : null);
            });
            FirstSlotCurrent Observe(object nonce)
            {
                var binding = new Binding(run, session.Selection, nonce);
                EvidenceReference E(EvidencePurpose p) => new("fixture-only", context, p, binding);
                const CreationPath path = CreationPath.IndependentFiveIslandOverwrite;
                return new(1, new(Operation.CreateModCampaign, 0, context, run, 0, path, binding, frozen.Difficulty), new(
                    new(1, 0, E(EvidencePurpose.SlotMapping)), null, new(E(EvidencePurpose.PreserveOtherSlots)),
                    new(0, E(EvidencePurpose.FirstSlotSideFiles)), new(run, 0, 10, E(EvidencePurpose.NativeSlotRange), true),
                    new(run, 0, SlotState.Occupied, 0, path, E(EvidencePurpose.OccupiedSlot), true, original)));
            }
            var initial = Observe(new object());
            var plan = new FirstSlotOperationPlan(run, FirstSlotOperationPlan.RequiredModeId, 1, context, 0,
                initial.Request, initial.Facts, new(initial.Request, 1, original,
                    new("simulation", context, EvidencePurpose.OverwriteConfirmation, initial.Request.Binding)));
            var scope = new Scope(context, 0, "source", "archive", new(initial.Request, initial.Facts.Mapping!, original));
            var adapter = new FirstSlotFileBackup(plan, source, parent,
                new(scope, "layout", LayoutKind.OrdinaryCampaignV35, Enumerable.Range(0, 11).ToArray()),
                new(scope, "table", 11), new(new FileInfo(Path.Combine(source, global)).Length, args[4]));
            transaction = new CampaignDrill(dir, adapter, plan, fileHash, args[0]);
            if (args[0] != "reselect") return await transaction.Run(session);
            using var coordinator = new FirstSlotTransactionCoordinator(transaction, session);
            var result = await coordinator.StartAsync(plan);
            return result.State == FirstSlotTransactionState.Rejected && transaction.HasBackup &&
                flow.CurrentChoice != frozen && flow.CurrentChoice?.Difficulty == difficulty &&
                transaction.Dispatches == 0 ? 0 : 1;
        }
        catch { return 1; }
    }
}

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using KingdomThreeIslands.Models;
using R = KingdomThreeIslands.Models.FiveIslandResumeIdentity;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;
using Splice = KingdomThreeIslands.Models.FirstSlotSpliceVerifier;

// 仅测试单写者。输入、备份只读，输出另建 staged。UI1 → 数组 0 为测试约定，进度非原生格式。
internal sealed class CampaignDrill(string dir, FirstSlotFileBackup backup, FirstSlotOperationPlan plan,
    byte[] originalFileHash, string scenario) : IFirstSlotSaveAdapter
{
    private Guid verified;
    internal int Dispatches { get; private set; }
    internal bool HasBackup => backup.PendingBackupId.HasValue;
    private R.Identity? creation;
    private FirstSlotAdapterReceipt? receipt;
    private byte[] entryHash = Array.Empty<byte>(), fileHash = Array.Empty<byte>();
    private string? layoutDigest;

    private static string LayoutDigest(V voyage) => Convert.ToHexString(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(Enumerable.Range(1, V.Count).Select(i => FiveIslandLayout.Generate(voyage, i)))));

    internal FirstSlotCurrent Review(FirstSlotCurrent current, object nonce)
    {
        if (backup.PendingBackupId is not Guid id) return current;
        var proof = backup.Verify(current, nonce, id);
        if (proof != null) verified = proof.BackupId;
        return current with { Facts = current.Facts with { Backup = proof } };
    }

    public Task<FirstSlotAdapterReceipt> PrepareBackupAsync(FirstSlotOperationPlan p, Guid id) =>
        backup.PrepareBackupAsync(p, id);

    private static byte[] Digest(Stream input)
    {
        using var hash = SHA256.Create();
        return hash.ComputeHash(input);
    }

    private static byte[] Unpack(string path, byte[] digest)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.LinkTarget != null || info.Length is <= 0 or > (16 << 20)) throw new InvalidDataException();
        using var input = info.OpenRead();
        if (!Digest(input).AsSpan().SequenceEqual(digest)) throw new InvalidDataException();
        input.Position = 0;
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        byte[] block = new byte[65536];
        int n;
        while ((n = gzip.Read(block)) > 0)
        {
            if (output.Length + n > Splice.MaxBytes) throw new InvalidDataException();
            output.Write(block, 0, n);
        }
        return output.ToArray();
    }

    public Task<FirstSlotAdapterReceipt> CommitAsync(FirstSlotOperationPlan p, Guid id)
    {
        if (++Dispatches != 1 || p != plan || id == Guid.Empty || id != verified || backup.PendingBackupId != null)
            throw new InvalidOperationException();
        var before = Unpack(Path.Combine(dir, "source", "global-v35"), originalFileHash);
        var original = p.Facts.Observation!.Original;
        var owner = new V.Context(p.ModeId, Guid.NewGuid(), p.UiSlot, 42, "offline-rules");
        creation = new(owner, p.PolicyRequest.SelectedDifficulty!.Value, 0, p.ContextId,
            p.NativeSlot, Guid.NewGuid(), p.OperationId, id);
        var voyage = V.Start(owner, 1, new(V.Technology.Wood, owner.CursedBaseline));
        if (scenario == "voyage")
        {
            voyage = voyage.Sail(owner, 1, 3, true, V.Outcome.Arrived).RecordPurchase(owner, V.Technology.Stone)
                .Sail(owner, 3, 1, true, V.Outcome.Arrived).Sail(owner, 1, 2, true, V.Outcome.Arrived)
                .ObserveMap(owner, 2, FiveIslandLayout.Site.Mount, true);
            if (V.OpenBonus(ref voyage, owner, 2) != 3 || !V.CollectBonus(ref voyage, owner, 2, 1))
                throw new InvalidDataException();
        }
        layoutDigest = LayoutDigest(voyage);
        var bytes = FiveIslandProgressDocument.Encode(creation, voyage);
        var oldHash = Convert.FromHexString(original.ContentDigest);
        entryHash = SHA256.HashData(bytes);
        var after = Splice.ReplaceEntry(before, 0, 10, oldHash, bytes) ?? throw new InvalidDataException();
        var staged = Path.Combine(dir, "staged");
        using (var output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            // 模拟保存 API 正常返回但跳过实际变更；验收路径只看独立读回的内容。
            using (var gzip = new GZipStream(output, CompressionLevel.Fastest, true))
                gzip.Write(scenario == "skip-write" ? before : after);
            output.Flush(true);
        }
        using (var input = File.OpenRead(staged)) fileHash = Digest(input);
        var disk = Unpack(staged, fileHash);
        if (!FiveIslandProgressDocument.VerifyReplacement(before, disk, creation, 10, oldHash, entryHash) ||
            scenario == "lost-receipt") throw new IOException();
        receipt = new(p.OperationId, p.ContextId, p.NativeSlot, FirstSlotReceiptPhase.Commit,
            true, "offline readback", p.PolicyRequest.Binding, id, original);
        return Task.FromResult(receipt);
    }

    internal async Task<int> Run(FirstSlotSession session)
    {
        using var coordinator = new FirstSlotTransactionCoordinator(this, session);
        var result = await coordinator.StartAsync(plan);
        bool unconfirmed = scenario is "lost-receipt" or "skip-write";
        var expected = unconfirmed ? FirstSlotTransactionState.CommitOutcomeUnknown : FirstSlotTransactionState.Committed;
        if (result.State != expected || creation == null || fileHash.Length != 32 ||
            (await coordinator.StartAsync(plan)).State != FirstSlotTransactionState.Rejected || Dispatches != 1) return 1;
        var authority = new Disk(dir, entryHash, fileHash, (p, r, c, i) =>
            p == plan && ReferenceEquals(r, result) && ReferenceEquals(c, receipt) && i == creation);
        if ((receipt == null) != unconfirmed || new R(dir, authority).TryPublish(creation, plan, result, receipt) == unconfirmed) return 1;
        // 父进程独立保留摘要，不从旁车获得。
        Console.WriteLine(JsonSerializer.Serialize(new { backupId = verified.ToString("N"),
            entry = Convert.ToHexString(entryHash), file = Convert.ToHexString(fileHash), layoutDigest }));
        return 0;
    }

    private sealed class Disk(string root, byte[] entry, byte[] file,
        Func<FirstSlotOperationPlan, FirstSlotTransactionResult, FirstSlotAdapterReceipt, R.Identity, bool>? authentic = null)
        : R.IAuthority, R.ILease
    {
        public R.ILease AcquireFirstSlot() => this;
        public void Dispose() { }
        public bool AuthenticCommit(FirstSlotOperationPlan p, FirstSlotTransactionResult r,
            FirstSlotAdapterReceipt c, R.Identity i) => authentic?.Invoke(p, r, c, i) == true;
        internal V? Voyage { get; private set; }
        public R.Identity? ReadVerified()
        {
            Voyage = null;
            byte[] doc;
            try { doc = Unpack(Path.Combine(root, "staged"), file); }
            catch (InvalidDataException) { return null; } // 本轮文件已变化或压缩数据损坏。
            if (!Splice.TryReadEntry(doc, 0, 10, out var bytes)) return null;
            Voyage = FiveIslandProgressDocument.ReadVerified(bytes, entry, out var creation);
            return creation;
        }
    }

    internal static int Resume(string root, Guid run, int difficulty, byte[] entry, byte[] file)
    {
        var disk = new Disk(root, entry, file);
        var id = disk.ReadVerified();
        if (id is not { NativeSlot: 0, EnvironmentId: "offline-scale" } || id.OperationId != run ||
            new R(root, disk).ReadForResume(id.Owner, difficulty) != id) return 2;
        var state = disk.Voyage!.Capture();
        Console.WriteLine(LayoutDigest(disk.Voyage));
        if (state.Current == 2)
            return disk.Voyage.FurthestUnlocked == 4 && state.Progress.Purchased == V.Technology.Stone &&
                disk.Voyage.At(3).Facility == V.Technology.Stone && !disk.Voyage.At(3).Mixed &&
                disk.Voyage.At(2) is { Mixed: true, Lighthouse: true, Unlocked: FiveIslandLayout.Site.Mount, BonusReleased: true } &&
                disk.Voyage.PendingDrops(2).SequenceEqual(new[] { 0, 2 }) &&
                !disk.Voyage.Completed ? 0 : 1;
        return disk.Voyage.FurthestUnlocked == 3 && state is { Current: 1, Islands.Length: 5, Progress.Purchased: V.Technology.Wood,
            Verdict: V.CampaignVerdict.Continuing } && state.Islands.Count(i => i.Visited) == 1 ? 0 : 1;
    }
}

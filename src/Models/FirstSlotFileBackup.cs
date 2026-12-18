using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LayoutKind = System.Runtime.InteropServices.LayoutKind;
using Microsoft.Win32.SafeHandles;
using static KingdomThreeIslands.Models.FirstSlotBackupCoverage;
using static KingdomThreeIslands.Models.FirstSlotWritePolicy;

namespace KingdomThreeIslands.Models;

/// <summary>
/// One trusted plan, one dispatch, one fresh proof. The host must authenticate the plan,
/// roots, V35 table and whole-global fingerprint together at observation time, and exclude
/// concurrent writers/namespace changes. The slot content digest is NOT a global file hash.
/// Use a private, existing backup parent. Failed attempts are never reused or deleted.
/// </summary>
internal sealed class FirstSlotFileBackup : IFirstSlotSaveAdapter
{
    private readonly FirstSlotOperationPlan _plan;
    private readonly Layout _layout;
    private readonly LandLimit _limit;
    private readonly Fingerprint _global;
    private readonly string _source, _parent;
    private int _started;
    private sealed record Seal(Guid Id, byte[] Manifest);
    private Seal? _seal;

    // Session readers receive a nonce, not the coordinator's generated id. This is a
    // lookup key only; Verify consumes the seal and the coordinator checks the id.
    internal Guid? PendingBackupId => Volatile.Read(ref _seal)?.Id;

    internal FirstSlotFileBackup(FirstSlotOperationPlan authenticated, string source, string parent,
        Layout layout, LandLimit limit, Fingerprint global)
    {
        _plan = authenticated;
        _source = source;
        _parent = parent;
        _layout = layout with { Lands = (int[])layout.Lands.Clone() };
        _limit = limit;
        _global = global;
    }

    private Snapshot Original => _plan.Facts.Observation!.Original;
    private Scope Scope => _layout.Scope;
    private string Root(Guid id) => Path.Combine(_parent, id.ToString("N"));
    private static void Require(bool ok)
    {
        if (!ok) throw new InvalidDataException("Inconsistent backup evidence.");
    }

    // Caller supplies the independently verified mapping and excludes concurrent writers.
    // This observes existing side files; it is not permission to replace or remove them.
    internal static (string Digest, int Present) ObserveSides(string source, int nativeSlot)
    {
        CheckDirectory(source);
        var names = Names(source);
        var inventory = SelectV35Targets(new(new("scan", nativeSlot, "source", "archive"), "scan", true,
            names, Array.Empty<string>())) ?? throw new InvalidDataException();
        var selected = new HashSet<string>(inventory.Originals, StringComparer.Ordinal);
        Require(selected.Remove("global-v35"));
        var count = selected.Count;
        var sides = new SortedDictionary<string, Fingerprint?>(StringComparer.Ordinal);
        for (int land = 0; land < 11; land++)
        {
            var name = FormattableString.Invariant($"island-v35-c{nativeSlot}-l{land}");
            sides.Add(name, selected.Remove(name) ? Hash(source, name) : null);
            // SelectV35Targets rejects any -temp in the inventory.
            sides.Add(name + "-temp", null);
        }
        Require(selected.Count == 0 && names.SequenceEqual(Names(source)));
        return (SideDigest(sides), count);
    }

    public Task<FirstSlotAdapterReceipt> PrepareBackupAsync(FirstSlotOperationPlan plan, Guid backupId)
    {
        bool success = false;
        if (ReferenceEquals(plan, _plan) && backupId != Guid.Empty && Interlocked.Exchange(ref _started, 1) == 0)
        {
            try
            {
                Require(Validate(plan.PolicyRequest, plan.Facts, false, plan.Intent).Allow &&
                    plan.Facts.Range is { Start: 0, EndExclusive: 10 } && _limit.MaxBiomeIslands == 11);
                var before = Inspect(backupId, null);
                var root = Root(backupId);
                NewDirectory(root);
                var files = Path.Combine(root, "files");
                NewDirectory(files);
                foreach (var name in before.Names)
                {
                    using var input = Open(Path.Combine(_source, name));
                    using var output = Create(Path.Combine(files, name));
                    input.CopyTo(output);
                    output.Flush(true);
                }
                using (var output = Create(Path.Combine(root, "manifest")))
                {
                    output.Write(before.Bytes);
                    output.Flush(true);
                }
                Reopen(new Seal(backupId, before.Bytes));
                Interlocked.Exchange(ref _seal, new Seal(backupId, before.Bytes));
                success = true;
            }
            catch (Exception) { /* No proof; leave partial directory for inspection. */ }
        }
        return Task.FromResult(new FirstSlotAdapterReceipt(_plan.OperationId, _plan.ContextId, _plan.NativeSlot,
            FirstSlotReceiptPhase.Backup, success, success ? "Verified backup." : "Backup rejected.",
            _plan.PolicyRequest.Binding, backupId, success ? Original : null));
    }

    // Called by the trusted session reader on its second read, not by copying the receipt.
    // The reader supplies independent current facts without a backup and its actual challenge.
    internal CompletedFirstSlotBackup? Verify(FirstSlotCurrent current, object challenge, Guid backupId)
    {
        var seal = Interlocked.Exchange(ref _seal, null);
        try
        {
            if (seal == null || seal.Id != backupId || current is not { UiSlot: 1, Request.Binding: { } binding } ||
                challenge == null || !ReferenceEquals(binding.Read, challenge) ||
                ReferenceEquals(challenge, _plan.PolicyRequest.Binding!.Read) ||
                !ReferenceEquals(binding.Selection, _plan.PolicyRequest.Binding.Selection) ||
                current.Request != (_plan.PolicyRequest with { Binding = binding }) ||
                !Validate(current.Request, current.Facts, false, _plan.Intent).Allow ||
                current.Facts.Observation!.Original != Original || current.Facts.Range is not { Start: 0, EndExclusive: 10 })
                return null;
            Reopen(seal);
            var proof = new CompletedFirstSlotBackup(_plan.NativeSlot,
                new(Convert.ToHexString(SHA256.HashData(seal.Manifest)), _plan.ContextId,
                    EvidencePurpose.FirstSlotBackup, binding), backupId, Original);
            return Validate(current.Request, current.Facts with { Backup = proof }, true, _plan.Intent).Allow ? proof : null;
        }
        catch (Exception) { return null; }
    }

    public Task<FirstSlotAdapterReceipt> CommitAsync(FirstSlotOperationPlan plan, Guid backupId) =>
        Task.FromException<FirstSlotAdapterReceipt>(new NotSupportedException("Backup only; no writer."));

    private void Reopen(Seal seal)
    {
        CheckRoots();
        string root = Root(seal.Id);
        CheckDirectory(root);
        Require(Names(root).SequenceEqual(new[] { "files", "manifest" }));
        using var disk = Open(Path.Combine(root, "manifest"));
        Require(disk.Length == seal.Manifest.Length && Digest(disk).SequenceEqual(SHA256.HashData(seal.Manifest)));
        Require(Inspect(seal.Id, Path.Combine(root, "files")).Bytes.SequenceEqual(seal.Manifest));
    }

    // Preflight models the expected mirror. Only a second, independent enumeration and
    // hashing of BOTH roots can publish a seal. The envelope is outside the payload.
    private (string[] Names, byte[] Bytes) Inspect(Guid id, string? files)
    {
        CheckRoots();
        if (files != null) CheckDirectory(files);
        string tag = id.ToString("N");
        var all = Names(_source);
        var inventory = SelectV35Targets(new(Scope, "inventory-" + tag, true, all,
            files == null ? Array.Empty<string>() : Names(files))) ?? throw new InvalidDataException();
        if (files == null) inventory = inventory with { Backups = inventory.Originals };
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes, new UTF8Encoding(false, true), true);
        writer.Write("first-slot-file-v1");
        writer.Write(tag);
        writer.Write(_plan.OperationId.ToString("N"));
        writer.Write(_plan.ModeId);
        writer.Write(_plan.ContextId);
        writer.Write(_plan.UiSlot);
        writer.Write(_plan.NativeSlot);
        writer.Write((int)_plan.PolicyRequest.Path);
        writer.Write(_plan.Facts.Mapping!.Evidence.SourceId);
        writer.Write(_plan.Intent?.Evidence.SourceId ?? "");
        writer.Write(Original.ContentDigest);
        writer.Write(Original.SideManifestDigest);
        writer.Write(_source);
        writer.Write(Root(id));
        writer.Write(Scope.OriginalRootId);
        writer.Write(Scope.BackupRootId);
        writer.Write(_layout.EvidenceId);
        writer.Write(_limit.EvidenceId);
        writer.Write(all.Length);
        var originals = new Dictionary<string, Fingerprint>(StringComparer.Ordinal);
        foreach (string name in all)
        {
            var fp = Hash(_source, name);
            originals.Add(name, fp);
            writer.Write(name);
            writer.Write(fp.Length);
            writer.Write(fp.Sha256);
        }
        Require(originals["global-v35"] == _global);
        var entries = new List<Entry>();
        var sides = new SortedDictionary<string, Fingerprint?>(StringComparer.Ordinal);
        void Add(string name, Role role)
        {
            originals.TryGetValue(name, out var original);
            var backup = files == null ? original : inventory.Backups.Contains(name) ? Hash(files, name) : null;
            var state = original == null ? Presence.ConfirmedAbsent : Presence.Present;
            entries.Add(new(Scope, "entry-" + tag, name, role, state, original, backup));
            writer.Write(name);
            writer.Write((int)role);
            writer.Write((int)state);
            writer.Write(backup?.Length ?? 0);
            writer.Write(backup?.Sha256 ?? "");
            if (name.StartsWith("island-", StringComparison.Ordinal)) sides.Add(name, original);
        }
        Add("global-v35", Role.SharedBackupOnly);
        Add("global-v35-temp", Role.Temporary);
        for (int i = 0; i < 11; i++)
        {
            string name = FormattableString.Invariant($"island-v35-c{_plan.NativeSlot}-l{i}");
            Add(name, Role.Island);
            Add(name + "-temp", Role.Temporary);
        }
        var result = _plan.Intent == null
            ? FirstSlotBackupCoverage.Evaluate(_plan.PolicyRequest, _plan.Facts.Mapping, _layout, entries.ToArray(), _limit, inventory)
            : EvaluateOverwrite(_plan.PolicyRequest, _plan.Facts, _plan.Intent, _layout, entries.ToArray(), _limit, inventory);
        Require(result.Complete);
        // Evaluate checks coverage only for ordinary plans; pin their side snapshot too.
        Require(string.Equals(Original.SideManifestDigest, SideDigest(sides), StringComparison.OrdinalIgnoreCase));
        Require(all.SequenceEqual(Names(_source)) && (files == null || inventory.Backups.SequenceEqual(Names(files))));
        writer.Flush();
        return (inventory.Originals, bytes.ToArray());
    }

    private static string[] Names(string path) => new DirectoryInfo(path).GetFileSystemInfos()
        .Select(f => f.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();

    private static Fingerprint Hash(string root, string name)
    {
        using var stream = Open(Path.Combine(root, name));
        long length = stream.Length;
        var hash = Digest(stream);
        Require(length > 0 && stream.Position == length && stream.Length == length);
        return new(length, Convert.ToHexString(hash));
    }

    private static byte[] Digest(Stream input)
    {
        using var sha = SHA256.Create();
        return sha.ComputeHash(input);
    }

    private void CheckRoots()
    {
        CheckDirectory(_source);
        CheckDirectory(_parent);
        string a = _source + Path.DirectorySeparatorChar, b = _parent + Path.DirectorySeparatorChar;
        Require(!a.StartsWith(b, StringComparison.OrdinalIgnoreCase) && !b.StartsWith(a, StringComparison.OrdinalIgnoreCase));
    }

    internal static void CheckDirectory(string path)
    {
        Require(Path.IsPathFullyQualified(path) && Path.GetFullPath(path) == path && !Path.EndsInDirectorySeparator(path));
        if (OperatingSystem.IsWindows())
            Require(path[1] == ':' && !path.Substring(2).Contains(':') && !path.Contains('~') &&
                new DriveInfo(path.Substring(0, 3)).DriveType == DriveType.Fixed);
        else Require(OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture == Architecture.X64);
        var parts = new Stack<DirectoryInfo>();
        for (DirectoryInfo? dir = new(path); dir != null; dir = dir.Parent) parts.Push(dir);
        foreach (var dir in parts)
            Require(!dir.Name.EndsWith('.') && !dir.Name.EndsWith(' ') && dir.Exists &&
                (dir.Attributes & FileAttributes.ReparsePoint) == 0 && dir.LinkTarget == null);
    }

    private static FileStream Create(string path) => new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);

    internal static FileStream Open(string path)
    {
        var file = new FileInfo(path);
        Require(file.Exists && file.LinkTarget == null &&
            (file.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Device | FileAttributes.Directory)) == 0);
        if (!OperatingSystem.IsWindows()) Require(Regular(path));
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (OperatingSystem.IsWindows())
                Require(GetFileInformationByHandle(stream.SafeFileHandle, out var info) && info.Links == 1);
            return stream;
        }
        catch { stream.Dispose(); throw; }
    }

    // Atomic exclusive creation, unlike Directory.CreateDirectory. Unsupported hosts fail closed.
    private static void NewDirectory(string path)
    {
        Require(OperatingSystem.IsWindows() ? CreateDirectoryW(path, IntPtr.Zero) : mkdir(path, 448) == 0);
        CheckDirectory(path);
    }

    [StructLayout(LayoutKind.Explicit, Size = 52)]
    private struct FileInformation { [FieldOffset(40)] internal uint Links; }
    [DllImport("kernel32.dll")]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation info);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool CreateDirectoryW(string path, IntPtr security);
    [DllImport("libc")] private static extern int mkdir(string path, uint mode);
    [StructLayout(LayoutKind.Explicit, Size = 144)]
    private struct LinuxX64Stat
    {
        [FieldOffset(16)] internal ulong Links;
        [FieldOffset(24)] internal uint Mode;
    }
    [DllImport("libc")] private static extern int lstat(string path, out LinuxX64Stat info);
    private static bool Regular(string path) => lstat(path, out var info) == 0 &&
        info.Links == 1 && (info.Mode & 0xf000) == 0x8000;
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using static KingdomThreeIslands.Models.FirstSlotWritePolicy;

namespace KingdomThreeIslands.Models;

/// <summary>仅检查外部证据的覆盖与一致性；不验证来源真伪，不授予写入或恢复权限。</summary>
internal static class FirstSlotBackupCoverage
{
    internal enum LayoutKind { OrdinaryCampaignV35 = 1 }
    internal enum Role { SharedBackupOnly = 1, Island, Temporary }
    internal enum Presence { Present = 1, ConfirmedAbsent }

    // 根是外部确认的规范标识，不是路径。布局证据须独立确认两根、文件形式和完整 land 集合。
    internal sealed record OverwriteBinding(Request Request, VerifiedUiSlotMapping Mapping, Snapshot Original);
    internal sealed record Scope(string ContextId, int NativeSlot, string OriginalRootId, string BackupRootId,
        OverwriteBinding? Overwrite = null);
    internal sealed record Layout(Scope Scope, string EvidenceId, LayoutKind Kind, int[] Lands);
    // 上限来自独立验证的普通 V35 文件名表，不从布局或现存文件推算。
    internal sealed record LandLimit(Scope Scope, string EvidenceId, int MaxBiomeIslands);
    // 两根独立完整枚举后仅保留目标域的实际逻辑名（含临时文件），不是全目录或清单的交集。
    // 后槽、挑战、demo 在域外隔离；混入即拒绝。目标域未知变体或越界旧岛不得预先滤掉。
    internal sealed record Inventory(Scope Scope, string EvidenceId, bool Complete, string[] Originals, string[] Backups);

    // Only for the verified V35 10 x 11 filename table. Never filter the backup root.
    internal static Inventory? SelectV35Targets(Inventory? full)
    {
        if (full is not { Complete: true, Scope.NativeSlot: >= 0 and < 10, Originals: not null, Backups: not null }) return null;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var selected = new List<string>();
        foreach (var name in full.Originals)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 64 || !seen.Add(name)) return null;
            if (name == "global-v35") { selected.Add(name); continue; }
            // 仅排除本机实测的非游戏档文件。FileBackup 仍将它们纳入原目录前后指纹。
            if (name == "steam_autocloud.vdf" || IsPretestArchive(name)) continue;
            var match = System.Text.RegularExpressions.Regex.Match(name,
                @"\A(?:(demo-)?island-v35-c([0-9])|island-v35-ch([1-9][0-9]{0,9}))-l(?:[0-9]|10)\z");
            if (!match.Success) return null;
            if (match.Groups[3].Success)
            {
                if (!int.TryParse(match.Groups[3].Value, out _)) return null;
                continue;
            }
            if (!match.Groups[1].Success && match.Groups[2].Value[0] - '0' == full.Scope.NativeSlot)
                selected.Add(name);
        }
        return full with { Originals = selected.ToArray(), Backups = (string[])full.Backups.Clone() };
    }

    private static bool IsPretestArchive(string name)
    {
        const string prefix = "global-v35.pretest-", continued = prefix + "continued-";
        if (!name.StartsWith(prefix, StringComparison.Ordinal) || !name.EndsWith(".bak", StringComparison.Ordinal))
            return false;
        bool followUp = name.StartsWith(continued, StringComparison.Ordinal);
        var stamp = name[(followUp ? continued.Length : prefix.Length)..^4];
        return DateTime.TryParseExact(stamp, !followUp && stamp.Length == 13 ? "yyyyMMdd-HHmm" : "yyyyMMdd-HHmmss",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }
    internal sealed record Fingerprint(long Length, string Sha256);
    // 同一逻辑名在两根下的观测；证实缺失时两边均不得有文件。
    internal sealed record Entry(Scope Scope, string EvidenceId, string Name, Role Role, Presence State,
        Fingerprint? Original, Fingerprint? Backup);
    internal readonly record struct Result(bool Complete, string Reason);

    internal static Result Evaluate(Request? request, VerifiedUiSlotMapping? mapping, Layout? layout, Entry[]? entries,
        LandLimit? limit, Inventory? inventory)
    {
        if (request?.Path != CreationPath.Ordinary || layout?.Scope?.Overwrite != null)
            return new(false, "Expected ordinary empty-slot coverage.");
        return CheckManifest(request, mapping, layout, entries, limit, inventory);
    }

    internal static Result EvaluateOverwrite(Request? request, Facts? facts, OverwriteIntent? intent,
        Layout? layout, Entry[]? entries, LandLimit? limit, Inventory? inventory)
    {
        var policy = Validate(request, facts, commit: false, intent: intent);
        if (!policy.Allow) return new(false, policy.Reason);
        if (request?.Path != CreationPath.IndependentFiveIslandOverwrite ||
            layout?.Scope?.Overwrite is not { } bound || bound.Request != request ||
            bound.Mapping != facts!.Mapping || bound.Original != facts.Observation!.Original)
            return new(false, "Manifest does not match the verified overwrite request, mapping or snapshot.");
        return CheckManifest(request, bound.Mapping, layout, entries, limit, inventory);
    }

    private static Result CheckManifest(Request request, VerifiedUiSlotMapping? mapping, Layout? layout,
        Entry[]? entries, LandLimit? limit, Inventory? inventory)
    {
        if (request is not { Operation: Operation.CreateModCampaign, NativeSlot: >= 0, Challenge: 0, HasSelectedDifficulty: true } ||
            !HasId(request.ContextId) || mapping is not { UiSlot: 1, Evidence: { Purpose: EvidencePurpose.SlotMapping } } ||
            mapping.NativeSlot != request.NativeSlot || !HasId(mapping.Evidence.SourceId) ||
            mapping.Evidence.ContextId != request.ContextId)
            return new(false, "Unverified UI slot 1 mapping or request.");

        if (layout is not { Scope: { } scope, Kind: LayoutKind.OrdinaryCampaignV35, Lands.Length: > 0 } ||
            !HasId(layout.EvidenceId) || scope.ContextId != request.ContextId || scope.NativeSlot != mapping.NativeSlot ||
            !RootId(scope.OriginalRootId) || !RootId(scope.BackupRootId) ||
            string.Equals(scope.OriginalRootId, scope.BackupRootId, StringComparison.OrdinalIgnoreCase))
            return new(false, "Unverified roots or ordinary campaign layout.");

        if (limit is not { MaxBiomeIslands: > 0 } || limit.Scope != scope || !HasId(limit.EvidenceId) ||
            limit.EvidenceId == layout.EvidenceId || layout.Lands.Length != limit.MaxBiomeIslands)
            return new(false, "Missing independent V35 land limit or incomplete land range.");

        if (inventory is not { Complete: true, Originals: not null, Backups: not null } || inventory.Scope != scope ||
            !HasId(inventory.EvidenceId) || inventory.EvidenceId == layout.EvidenceId || inventory.EvidenceId == limit.EvidenceId)
            return new(false, "Missing independent complete inventory.");

        if (entries is null || entries.Length != 2L + 2L * limit.MaxBiomeIslands)
            return new(false, "Wrong manifest size.");

        var originals = new HashSet<string>(inventory.Originals, StringComparer.Ordinal);
        var backups = new HashSet<string>(inventory.Backups, StringComparer.Ordinal);
        if (originals.Count != inventory.Originals.Length || backups.Count != inventory.Backups.Length)
            return new(false, "Duplicate inventory name.");

        var expected = new Dictionary<string, Role>(StringComparer.Ordinal)
        {
            ["global-v35"] = Role.SharedBackupOnly,
            ["global-v35-temp"] = Role.Temporary
        };
        foreach (int land in layout.Lands)
        {
            string name = FormattableString.Invariant($"island-v35-c{scope.NativeSlot}-l{land}");
            if (land < 0 || land >= limit.MaxBiomeIslands || expected.ContainsKey(name))
                return new(false, "Invalid or duplicate land.");
            expected.Add(name, Role.Island);
            expected.Add(name + "-temp", Role.Temporary);
        }

        var sides = scope.Overwrite == null ? null : new SortedDictionary<string, Fingerprint?>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (entry is null || entry.Scope != scope || !HasId(entry.EvidenceId) || entry.Name is null ||
                entry.EvidenceId == inventory.EvidenceId || entry.EvidenceId == limit.EvidenceId ||
                !expected.TryGetValue(entry.Name, out var role) || entry.Role != role)
                return new(false, "Unexpected, duplicate or unverified manifest entry.");
            expected.Remove(entry.Name);

            if (entry.State == Presence.ConfirmedAbsent)
            {
                if (role == Role.SharedBackupOnly || entry.Original != null || entry.Backup != null)
                    return new(false, "Missing shared backup or contradictory absence evidence.");
            }
            else if (entry.State != Presence.Present || role == Role.Temporary ||
                !originals.Remove(entry.Name) || !backups.Remove(entry.Name) ||
                !Valid(entry.Original) || entry.Original != entry.Backup)
                return new(false, "Unknown state, residual temporary file or inconsistent backup.");

            if (sides != null && entry.Name.StartsWith("island-", StringComparison.Ordinal))
                sides.Add(entry.Name, entry.Original);
        }

        if (originals.Count != 0 || backups.Count != 0)
            return new(false, "Unaccounted file in original or backup inventory.");

        if (sides != null && !string.Equals(SideDigest(sides), scope.Overwrite!.Original.SideManifestDigest,
            StringComparison.OrdinalIgnoreCase)) return new(false, "Side manifest differs from the confirmed snapshot.");

        return new(true, "Backup coverage only; never restore the entire shared global file.");
    }

    // Only after checking scope and completeness. Missing names and temporary files are explicit.
    internal static string SideDigest(SortedDictionary<string, Fingerprint?> sides)
    {
        var text = new StringBuilder("first-slot-sides-v1\n");
        foreach (var (name, file) in sides)
            text.Append(name).Append('\t').Append(file == null ? "absent" :
                FormattableString.Invariant($"{file.Length}\t{file.Sha256.ToUpperInvariant()}")).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private static bool HasId(string? id) => !string.IsNullOrWhiteSpace(id) && id.Trim() == id;

    private static bool RootId(string? id)
    {
        if (!HasId(id)) return false;
        foreach (char c in id!)
            if (c is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_'))
                return false;
        return true;
    }

    private static bool Valid(Fingerprint? file)
    {
        if (file is not { Length: > 0, Sha256.Length: 64 }) return false;
        foreach (char c in file.Sha256)
            if (!Uri.IsHexDigit(c)) return false;
        return true;
    }
}

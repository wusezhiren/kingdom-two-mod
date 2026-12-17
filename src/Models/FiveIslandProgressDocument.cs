using System;
using System.Text.Json;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;

namespace KingdomThreeIslands.Models;

// 独立战役进度格式。仅处理内存字节，不作为原版 CampaignSaveData 的序列化格式。
internal static class FiveIslandProgressDocument
{
    private const int Limit = 1 << 20;
    // v1 没有首访序号，无法还原科技点和混编；不猜测旧测试档的顺序。
    private const int CurrentVersion = 2;
    private sealed record Document(int Version, Identity Creation, FiveIslandVoyage.Snapshot Voyage);

    internal static byte[] Encode(Identity creation, FiveIslandVoyage voyage)
    {
        var data = new Document(CurrentVersion, creation, voyage.Capture());
        if (!FiveIslandResumeIdentity.Valid(creation) || data.Voyage.Owner != creation.Owner)
            throw new ArgumentException("Campaign identity mismatch.");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(data);
        if (bytes.Length > Limit) throw new ArgumentException("Campaign progress exceeds limit.");
        return bytes;
    }

    // 仅核验已解压的副本和冻结的本次身份。首槽索引必须事先独立确认。
    internal static bool VerifyReplacement(ReadOnlySpan<byte> before, ReadOnlySpan<byte> disk,
        Identity expected, int count, ReadOnlySpan<byte> oldDigest, ReadOnlySpan<byte> expectedDigest)
    {
        if (!FiveIslandResumeIdentity.Valid(expected) ||
            !FirstSlotSpliceVerifier.Verify(before, disk, expected.NativeSlot, count, oldDigest, expectedDigest) ||
            !FirstSlotSpliceVerifier.TryReadEntry(disk, expected.NativeSlot, count, out var bytes)) return false;
        return ReadVerified(bytes, expectedDigest, out var actual) != null && actual == expected;
    }

    // expectedDigest 必须来自本次独立提交记录，不能取自待读文件或续玩旁车。
    internal static FiveIslandVoyage? ReadVerified(ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> expectedDigest,
        out Identity? creation)
    {
        creation = null;
        if (bytes.Length is 0 or > Limit || expectedDigest.Length != 32 ||
            !System.Security.Cryptography.SHA256.HashData(bytes).AsSpan().SequenceEqual(expectedDigest)) return null;
        try
        {
            var data = JsonSerializer.Deserialize<Document>(bytes);
            if (data is not { Version: CurrentVersion, Creation: { } id, Voyage: { } snapshot } ||
                !FiveIslandResumeIdentity.Valid(id) || !bytes.SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(data))) return null;
            var voyage = FiveIslandVoyage.Restore(id.Owner, snapshot);
            creation = id;
            return voyage;
        }
        catch (JsonException) { return null; }
        catch (ArgumentException) { return null; }
    }
}

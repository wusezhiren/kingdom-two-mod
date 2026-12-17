using System.Security.Cryptography;
using System.Text;
using KingdomThreeIslands.Models;

internal static class SpliceTests
{
    // Binary stdin only. No save paths, parser fragments or data in the output.
    internal static int CheckInput()
    {
        try
        {
            using var input = new BinaryReader(Console.OpenStandardInput());
            byte[] Document()
            {
                int length = input.ReadInt32();
                if (length is < 1 or > FirstSlotSpliceVerifier.MaxBytes) throw new InvalidDataException();
                var bytes = input.ReadBytes(length);
                if (bytes.Length != length) throw new EndOfStreamException();
                return bytes;
            }
            var from = input.ReadBytes(32);
            var to = input.ReadBytes(32);
            var before = Document();
            var after = Document();
            if (input.BaseStream.ReadByte() != -1) return 1;
            return FirstSlotSpliceVerifier.Verify(before, after, 0, 10, from, to) ? 0 : 2;
        }
        catch { return 1; }
    }

    internal static void Run()
    {
        static byte[] B(string text) => Encoding.UTF8.GetBytes(text);
        static byte[] Digest(string text) => SHA256.HashData(B(text));
        const string old = "{\"岛\":1}", next = "{\"new\":[true,{},null]}", later = "{\"day\":99}";
        static string Doc(string entry, string other = later) =>
            "{\"meta\":{\"campaigns\":[1]},\"camp\\u0061igns\":[ " + entry + "," + other + " ],\"尾\":1.0}";
        var before = B(Doc(old));
        var after = B(Doc(next));
        byte[]? Replace(string value, string expected = old) =>
            FirstSlotSpliceVerifier.ReplaceEntry(before, 0, 2, Digest(expected), B(value));
        if (Replace(next) is not { } candidate || !candidate.SequenceEqual(after) ||
            Replace(next, later) != null || Replace(old) != null || Replace(next + ",{}") != null ||
            !FirstSlotSpliceVerifier.TryReadEntry(before, 1, 2, out var sibling) || !sibling.SequenceEqual(B(later)) ||
            !before.SequenceEqual(B(Doc(old)))) throw new Exception("candidate or source changed");
        bool Check(byte[] left, byte[] right, int index = 0, int count = 2) =>
            FirstSlotSpliceVerifier.Verify(left, right, index, count, Digest(old), Digest(next));
        if (!Check(before, after) || Check(before, after, 1) || Check(before, after, -1) || Check(before, after, 0, 3) ||
            Check(after, before) || Check(before, before) || Check(before, B(Doc(next).Replace("1.0", "1"))) ||
            Check(before, B(Doc(next).Replace("[ ", "["))) || Check(before, B(Doc(next, "null"))))
            throw new Exception("splice boundaries");

        // Another slot progressed after the backup. A whole-file restore must fail.
        bool Restored(string result) => FirstSlotSpliceVerifier.Verify(after, B(result), 0, 2, Digest(next), Digest(old));
        if (!Restored(Doc(old)) || Restored(Doc(old, "{\"day\":1}"))) throw new Exception("stale rollback");
        foreach (var bad in new[] { "{}", "[]", "null", "{\"a\":1,\"\\u0061\":2}", "{\"s\":\"\\ud800\"}" })
            if (Replace(bad) != null || FirstSlotSpliceVerifier.Verify(before, B(Doc(bad)), 0, 2, Digest(old), Digest(bad)))
                throw new Exception("invalid target");
        foreach (var bad in new[] { "{\"a\":1,\"a\":2}", "\"\\udc00\"", "01", new string('1', 4097) })
            if (Check(B(Doc(old, bad)), B(Doc(next, bad)))) throw new Exception("invalid sibling");
        foreach (var suffix in new[] { "{}", ",\"campaigns\":[]}" })
        {
            string Malformed(string s) => suffix[0] == ',' ? s[..^1] + suffix : s + suffix;
            if (Check(B(Malformed(Doc(old))), B(Malformed(Doc(next))))) throw new Exception("invalid root");
        }
        Console.WriteLine("PASS exact splice: UTF-8, bound digests, latest siblings, stale rollback and malformed input");
    }
}

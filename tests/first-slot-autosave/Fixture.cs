using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Models;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;
using Native = KingdomThreeIslands.Models.FiveIslandNativeProgress;
using Policy = KingdomThreeIslands.Models.FirstSlotWritePolicy;
using Source = KingdomThreeIslands.Models.FirstSlotSaveResultSource;
using Trace = KingdomThreeIslands.Core.FirstSlotRequestTrace;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

// 三份互相独立的合成全局副本。最新副本含共享变动、九项更新和一项替档。
internal sealed class Fixture
{
    internal static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
    internal static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    internal readonly Identity Id;
    internal readonly V Voyage;
    internal readonly FirstSlotAutosave Adapter;
    internal FirstSlotAutosave.Selection Selected;
    internal FirstSlotAutosave.Selection? Current;
    internal Trace.Dispatch Job;
    internal string Before, Output, Latest;
    internal readonly string Expected;
    internal readonly string OriginalEntry, NewEntry;
    internal Action? DuringRead;
    internal byte[]? Frozen;
    internal TaskStatus Status = TaskStatus.RanToCompletion;
    internal uint Flags = 0x48;
    internal Source ResultSource = Source.DotNetAgentTask;

    internal Fixture(int island = 1, int difficulty = 2, bool progress = false, int? second = null)
    {
        V.Context owner = new(V.ModeId, Guid.NewGuid(), 1, 421, "fixture");
        Id = new(owner, difficulty, 0, "offline", 0, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var voyage = V.Start(owner, 1, new(V.Technology.Wood, owner.CursedBaseline));
        int next = second ?? (island == 3 ? 3 : 2);
        foreach (int stop in new[] { next, 5 - next, 4, 5 })
        {
            if (voyage.Current == island) break;
            voyage = voyage.Sail(owner, voyage.Current, stop, true, V.Outcome.Arrived);
        }
        Voyage = progress ? voyage.ObserveIsland(owner, island, "new-state", false) : voyage;
        OriginalEntry = Entry(voyage, Id, "original");
        NewEntry = Entry(Voyage, Id, "saved");
        Before = Global(OriginalEntry, "before");
        Output = Global(NewEntry, "output");
        Latest = Global(OriginalEntry, "latest");
        Expected = Global(NewEntry, "latest");

        Guid operation = Guid.NewGuid();
        Policy.EvidenceReference evidence = new("offline", Id.EnvironmentId, Policy.EvidencePurpose.SlotMapping,
            new(operation, new(), new()));
        var panel = new Trace.Panel(80, 81, 17, 53, 1, 0, 0, 0, new(1, 0, evidence));
        ProbeSampling.Target.Snapshot target = new(1, 2, 3, 7, 4, 0, 0, 0, 10, 12, 0, 0,
            new(5, 6, 7, 8, 9, 10, 11, 12, 13));
        var request = new Trace.Context(panel, Id.EnvironmentId, true, 4, 90, new(0, island - 1, target));
        Job = new(new(operation, 1, 1), 101, 90, 201);
        Current = Selected = new(request, Id, Digest(Bytes(OriginalEntry)), Digest(FiveIslandProgressDocument.Encode(Id, voyage)),
            Digest(FiveIslandProgressDocument.Encode(Id, Voyage)));
        Adapter = new(() => { DuringRead?.Invoke(); return Current; });
    }

    internal static string Entry(V voyage, Identity id, string state)
    {
        int land = voyage.Current - 1;
        var marker = Native.Encode(new(1, 0, 0, id.Difficulty, land, V.Count), id, voyage);
        var menu = Native.Project(voyage);
        var islands = new object?[V.Count];
        foreach (int index in menu.Visited)
            islands[index] = new
            {
                land = index, biome = 2, playTimeDays = 7, savedWithRevisions = new[] { 35 },
                objects = new[] { new { name = "world", componentData2 = new[] {
                    new { name = "camp", type = "state", data = index == land ? state : "away" }
                } } }
            };
        return JsonSerializer.Serialize(new
        {
            realStartDateTime = 9000, biomeIndex = 2, challengeId = 0, difficultyLevel = id.Difficulty, reign = 4,
            currentLand = land, maxIslands = V.Count, customChallengeSettingsString = marker, playTimeDays = 51,
            _islands = islands, furthestUnlockedLand = menu.FurthestLand, furthestUnlockedTech = (int)menu.Purchased + 1,
            visitedIslands = menu.Visited, securedIslands = menu.Secured
        });
    }

    internal static string Global(string entry, string version, int count = 10)
    {
        var rows = Enumerable.Range(1, count - 1).Select(i => JsonSerializer.Serialize(new
        {
            realStartDateTime = version == "latest" && i == 4 ? 777 : 9000 + i, biomeIndex = 2, challengeId = 0,
            payload = new { index = i, version }
        }));
        return "{ \"_currentCampaign\":0,\"_currentChallenge\":0, \"version\":\"" + version +
            "\", \"precise\":1.230e+02,\n\"campaigns\": [ \n " + entry + ", " + string.Join(",\n", rows) +
            " ],\"shared\":[\"" + version + "\",\"\\u971c\",9007199254740993] }\n";
    }

    internal void Begin() => Adapter.Begin(Selected, Bytes(Before));
    internal void Dispatch() => Adapter.Dispatched(Job, Frozen ?? SHA256.HashData(Bytes(Output)));
    internal void Start()
    {
        Begin();
        Adapter.SaveEntered(Job.Call);
        Dispatch();
        Adapter.SaveReturned(Job.Call);
    }
    internal void Complete()
    {
        Adapter.TaskResult(Job.Task, ResultSource, Status, Flags);
        Adapter.WrapperReturned(Job.Wrapper, Source.GlobalCallbackWrapper, Flags);
    }
    internal byte[]? Finish() => Adapter.Finish(Job.Call, Bytes(Before), Bytes(Output), Bytes(Latest));
    internal byte[]? Run() { Start(); Complete(); return Finish(); }
}

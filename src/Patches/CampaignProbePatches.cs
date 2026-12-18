using SavePoint = KingdomThreeIslands.Core.SaveObservation.Point;
using Target = KingdomThreeIslands.Core.ProbeSampling.Target;
using SampleState = KingdomThreeIslands.Core.ProbeSampling.Changes;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using KingdomThreeIslands.Core;

namespace KingdomThreeIslands.Patches;

/// <summary>阶段 0 白名单，只被动观察难度、档槽界面、战役索引和保存事件。</summary>
internal static partial class CampaignProbePatches
{
    private const int MaxSlotSamples = 32;
    private const string SlotEvidenceLimit = "Not rendering or persistence proof; UI slot mapping unverified; occupancy=unknown; topPage=unknown; writeAllowed=false.";
    private const BindingFlags TargetFlags = BindingFlags.Instance | BindingFlags.Public |
        BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    private static ProbeSession? _session;
    // 仅用于废弃旧的入口选择。相同标记不证明战役身份或写权限。
    private static long _selectionRevision;
    internal static long SelectionRevision => Interlocked.Read(ref _selectionRevision);

    internal static void Install(Harmony harmony, ManualLogSource log, bool observeSaves)
    {
        var whitelist = new Dictionary<MethodBase, MethodInfo>
        {
            [FindTarget(typeof(CampaignSaveData), nameof(CampaignSaveData.ApplyToScene), Type.EmptyTypes)] =
                FindPostfix(nameof(AfterApplyToScene)),
            [FindTarget(typeof(BiomeSelect), nameof(BiomeSelect.ChangeSelectedDifficulty), typeof(Side), typeof(bool))] =
                FindPostfix(nameof(AfterChangeSelectedDifficulty)),
            [FindTarget(typeof(SaveDataPanel), nameof(SaveDataPanel.Setup), typeof(int))] =
                FindPostfix(nameof(AfterSaveDataPanelSetup)),
            [FindTarget(typeof(UI.SaveSlotsMenu), nameof(UI.SaveSlotsMenu.LoadCampaign), typeof(int))] =
                FindPostfix(nameof(AfterLoad)),
            [FindTarget(typeof(UI.SaveSlotsMenu), nameof(UI.SaveSlotsMenu.StartNewCampaign), typeof(int))] =
                FindPostfix(nameof(AfterStart)),
            [FindTarget(typeof(UI.SaveSlotsMenu), nameof(UI.SaveSlotsMenu.RestartCampaign), typeof(int))] =
                FindPostfix(nameof(AfterRestart)),
            [FindTarget(typeof(UI.SaveSlotsMenu), nameof(UI.SaveSlotsMenu.OnBackButtonClick))] =
                FindPostfix(nameof(AfterBack)),
            [FindTarget(typeof(GlobalSaveData), "set_currentCampaign", typeof(int))] =
                FindPostfix(nameof(AfterSwitch)),
            [FindReturningTarget(typeof(GlobalSaveData), nameof(GlobalSaveData.CreateNewCampaign),
                typeof(CampaignSaveData), typeof(int), typeof(int))] = FindPostfix(nameof(AfterCreate))
        };

        // 原九项不能观察保存调用或结果。四个额外 Postfix 只在已审计版本整组启用。
        var saves = SaveObservation.Configure(observeSaves, ref whitelist, AddSaveTargets);
        if (observeSaves && saves is null)
            TryLog(log, LogLevel.Info, "saveObservation binding=unknown firstSave=unknown");

#if LEVEL_OBSERVATION
        AddLevelTargets(whitelist);
#endif
        foreach (var (target, postfix) in whitelist)
            harmony.Patch(target, postfix: new HarmonyMethod(postfix));

        VerifyOwner(harmony.Id, whitelist);
        Volatile.Write(ref _session, new ProbeSession(log, saves));
        var targets = string.Join("; ", whitelist.Keys.Select(target => $"{target.DeclaringType?.Name}.{target.Name} postfixes=1"));
        TryLog(log, LogLevel.Info, $"Phase 0 owner verification passed: targets={whitelist.Count}; {targets}; other patch records=0.");
    }

    private static bool AddSaveTargets(Dictionary<MethodBase, MethodInfo> whitelist)
    {
        try
        {
            // T03result: _Run 委托目标 MethodDef 0x06001B55。编译器生成名不可跨版本推断。
            var module = typeof(Game).Module;
            if (!SaveInterop.Matches(module)) return false;
            var callbackType = typeof(Game).GetNestedType("__c", BindingFlags.Public | BindingFlags.NonPublic);
            var closure = typeof(GlobalSaveData).GetNestedType("__c__DisplayClass90_0", BindingFlags.Public | BindingFlags.NonPublic);
            if (callbackType is null || closure is null) return false;
            var island = FindIslandSave();
            var save = FindTarget(typeof(GlobalSaveData), "SaveAsync", typeof(Il2CppSystem.Action<Coatsink.Common.SaveLoadResult>));
            var callback = FindTarget(callbackType, "__Run_b__124_8", typeof(Coatsink.Common.SaveLoadResult));
            // 原生 0x060040CB 为传给 Filer 的包装回调；跳过保存时可直接调用原委托。
            var wrapper = FindTarget(closure, "_SaveAsync_b__0", typeof(Coatsink.Common.SaveLoadResult));
            if (!SaveInterop.Matches(module, island, save, callback, wrapper)) return false;
            var returned = FindPostfix(nameof(AfterSaveReturned));
            var completed = FindPostfix(nameof(AfterGameCallback));
            whitelist.Add(island, FindPostfix(nameof(AfterIslandSave)));
            whitelist.Add(save, returned);
            whitelist.Add(callback, completed);
            whitelist.Add(wrapper, FindPostfix(nameof(AfterGlobalCallbackWrapper)));
            return true;
        }
        catch (Exception) { return false; }
    }

    internal static void Uninstall(Harmony harmony)
    {
        // 先停用采样；即使卸载不完整，残留回调也不再读取游戏状态。
        var session = Interlocked.Exchange(ref _session, null);
        try { harmony.UnpatchSelf(); }
        finally { VerifyOwner(harmony.Id, null); }
        if (session is not null)
            TryLog(session.Log, LogLevel.Info, "Phase 0 owner verification passed after uninstall: patch records=0.");
    }

    private static MethodInfo FindTarget(Type type, string name, params Type[] parameters) =>
        FindReturningTarget(type, name, typeof(void), parameters);

    private static MethodInfo FindReturningTarget(Type type, string name, Type result, params Type[] parameters)
    {
        var target = type.GetMethod(name, TargetFlags, binder: null, types: parameters, modifiers: null);
        if (target is null || target.ReturnType != result || target.IsGenericMethod ||
            !target.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(parameters))
            throw new MissingMethodException($"Expected declared instance {result.Name} {type.Name}.{name}({string.Join(", ", parameters.Select(p => p.Name))}).");
        return target;
    }

    private static MethodInfo FindPostfix(string name) => typeof(CampaignProbePatches)
        .GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic) ?? throw new MissingMethodException(name);

    private static void VerifyOwner(string owner, IReadOnlyDictionary<MethodBase, MethodInfo>? whitelist)
    {
        var missing = whitelist is null ? new HashSet<MethodBase>() : new HashSet<MethodBase>(whitelist.Keys);
        foreach (var target in Harmony.GetAllPatchedMethods())
        {
            var info = Harmony.GetPatchInfo(target);
            if (info is null) continue;

            var postfixes = info.Postfixes.Where(patch => patch.owner == owner).ToArray();
            var hasOtherPatches = info.Prefixes.Any(patch => patch.owner == owner) ||
                info.Transpilers.Any(patch => patch.owner == owner) ||
                info.Finalizers.Any(patch => patch.owner == owner) ||
                info.ILManipulators.Any(patch => patch.owner == owner);
            if (postfixes.Length == 0 && !hasOtherPatches) continue;
            if (whitelist is null || !whitelist.TryGetValue(target, out var expected) ||
                postfixes.Length != 1 || !expected.Equals(postfixes[0].PatchMethod) || hasOtherPatches)
                throw new InvalidOperationException($"Phase 0 owner verification found unexpected patch records on {target.DeclaringType?.Name}.{target.Name}.");
            missing.Remove(target);
        }
        if (missing.Count != 0)
            throw new InvalidOperationException("Phase 0 owner verification is missing expected postfix records.");
    }

    internal static bool TryLog(ManualLogSource log, LogLevel level, string message, Exception? error = null)
    {
        try
        {
            log.Log(level, error is null ? message : $"{message}: {error.GetType().Name}");
            return true;
        }
        catch (Exception) { return false; }
    }

    // 包装层不捕获变量：编译器生成的闭包分配也必须位于异常边界内。
    private static void AfterApplyToScene(CampaignSaveData __instance)
    {
        try { ObserveApply(__instance); } catch (Exception) { }
    }

    private static void AfterChangeSelectedDifficulty(BiomeSelect __instance)
    {
        try { ObserveDifficulty(__instance); } catch (Exception) { }
    }

    private static void AfterSaveDataPanelSetup(SaveDataPanel __instance, int __0)
    {
        try { ObserveSetup(__instance, __0); } catch (Exception) { }
    }

    private static void ObserveApply(CampaignSaveData instance)
    {
#if LEVEL_OBSERVATION
        ObserveLevel("campaign-applied", campaign: instance);
#endif
        var session = Volatile.Read(ref _session);
        if (session is null) return;
        ObserveTarget(session, Target.Point.Apply, instance);
    }

    private static void ObserveDifficulty(BiomeSelect __instance)
    {
        var session = Volatile.Read(ref _session);
        if (session is null) return;
        ObserveTarget(session, Target.Point.Difficulty);
        Observe(session, session.Menu, "ChangeSelectedDifficulty", () => ReadMenuDifficulty(__instance));
    }

    private static void AfterLoad(UI.SaveSlotsMenu __instance, int __0)
    {
        try { Trace(SlotEvent.Load, __0, __instance); } catch (Exception) { }
    }

    private static void AfterStart(UI.SaveSlotsMenu __instance, int __0)
    {
        try { Trace(SlotEvent.Start, __0, __instance); } catch (Exception) { }
    }

    private static void AfterRestart(UI.SaveSlotsMenu __instance, int __0)
    {
        try { Trace(SlotEvent.Restart, __0, __instance); } catch (Exception) { }
    }

    private static void AfterBack()
    {
        try { Trace(SlotEvent.Back, null); } catch (Exception) { }
    }

    private static void AfterSwitch(int __0)
    {
        try
        {
            Interlocked.Increment(ref _selectionRevision);
            var session = Volatile.Read(ref _session);
            session?.Saves?.Invalidate();
            session?.Target.Switch(__0);
            session?.Structure.MarkUsed();
            Trace(SlotEvent.Switch, __0);
        }
        catch (Exception) { }
    }

    internal static void ObserveStructure(ManualLogSource log)
    {
        try
        {
            var session = Volatile.Read(ref _session);
            if (session is null || !ReferenceEquals(session.Log, log)) return;
            ObserveTarget(session, Target.Point.Tick);
            session.Structure.Tick(ReadMarkedStructure, line => ReferenceEquals(session, Volatile.Read(ref _session)) &&
                TryLog(log, LogLevel.Info, line));
        }
        catch (Exception) { /* 独立于其他心跳。 */ }
    }

    private static string ReadMarkedStructure()
    {
        SlotPairing.Once(ReadPairRows);
        return ReadStructure();
    }

    private static SlotPairing.Row?[]? ReadPairRows()
    {
        var global = GlobalSaveData._loaded;
        var list = global?.campaigns;
        if (list is null) return null;
        var version = list._version;
        var count = list._size;
        var items = list._items;
        if (items is null || count is < 1 or > SlotPairing.Limit || count > items.Length) return null;
        var rows = new SlotPairing.Row?[count];
        var ids = new IntPtr[count];
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < count; i++)
            {
                var item = items[i];
                var id = item is null ? IntPtr.Zero : item.Pointer;
                if (item is not null && id == IntPtr.Zero) return null;
                SlotPairing.Row? row = item is null ? null :
                    new SlotPairing.Row(item.realStartDateTime, item.biomeIndex, item.challengeId);
                if (pass == 0) { ids[i] = id; rows[i] = row; }
                else if (ids[i] != id || rows[i] != row) return null;
            }
            if (list._version != version || list._size != count || list._items?.Pointer != items.Pointer ||
                global!.campaigns?.Pointer != list.Pointer || GlobalSaveData._loaded?.Pointer != global.Pointer)
                return null;
        }
        return rows;
    }

    private static string ReadStructure()
    {
        const string unknown = "structure=unknown";
        var global = GlobalSaveData._loaded;
        if (global is null) return unknown;
        var list = global.campaigns;
        if (list is null) return unknown;
        var version = list._version;
        var count = list._size;
        var items = list._items;
        if (items is null || count < 0 || count > ProbeSampling.Structure.MaxItems || count > items.Length)
            return unknown;
        var ids = new IntPtr[count];
        for (int i = 0; i < count; i++)
        {
            var item = items[i];
            ids[i] = item is null ? IntPtr.Zero : item.Pointer;
        }
        var stable = list._version == version && list._size == count && list._items?.Pointer == items.Pointer &&
            global.campaigns?.Pointer == list.Pointer && GlobalSaveData._loaded?.Pointer == global.Pointer;
        return ProbeSampling.Structure.Describe(ids, stable);
    }

    private static MethodInfo FindIslandSave()
    {
        var save = typeof(IslandSaveData).GetMethod(nameof(IslandSaveData.Save),
            BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly | BindingFlags.ExactBinding,
            null, new[] { typeof(int), typeof(int), typeof(int) }, null);
        return save != null && !save.IsGenericMethod && save.ReturnType == typeof(void)
            ? save : throw new MissingMethodException();
    }

    private static void AfterIslandSave(int __0, int __1, int __2)
    {
        try
        {
#if LEVEL_OBSERVATION
            OnIslandSave(__0, __1, __2);
#endif
#if PROFILE_DRILL
            ProfileDrill.ObserveIsland(new(__0, __1, __2));
#endif
            ObserveSave(SavePoint.IslandSaveReturned, island: new(__0, __1, __2));
        }
        catch (Exception) { }
    }

    private static void AfterSaveReturned(GlobalSaveData __instance)
    {
#if PROFILE_DRILL
        try { ProfileDrill.ObserveReturn(__instance); } catch (Exception) { }
#endif
        try { ObserveSave(SavePoint.SaveReturned, __instance); } catch (Exception) { }
    }

    // 只读原回调已经消费的值；不接触委托，也不在可能的工作线程上访问游戏状态。
    private static void AfterGameCallback(Coatsink.Common.SaveLoadResult __0)
    {
        try { ObserveSave(SavePoint.GameCallback, flags: (int)__0); } catch (Exception) { }
    }

    // 包装器内部会先调用原委托；此 Postfix 可能晚于 GameCallback，也可能缺席。
    private static void AfterGlobalCallbackWrapper(Coatsink.Common.SaveLoadResult __0
#if PROFILE_DRILL
        , GlobalSaveData.__c__DisplayClass90_0 __instance
#endif
    )
    {
#if PROFILE_DRILL
        try { ProfileDrill.ObserveWrapper(__instance.Pointer, (uint)__0); } catch (Exception) { }
#endif
        try { ObserveSave(SavePoint.GlobalCallbackWrapper, flags: (int)__0); } catch (Exception) { }
    }

    private static void ObserveSave(SavePoint point, GlobalSaveData? receiver = null, int? challenge = null, int? flags = null,
        CampaignSaveData? created = null, int? index = null, Action? observeCreation = null,
        SaveObservation.IslandCall? island = null)
    {
        var session = Volatile.Read(ref _session);
        if (session?.Saves is not { Exhausted: false } saves) return;
#if LEVEL_OBSERVATION
        if (point == SavePoint.SaveReturned) ObserveLevel("global-save-return");
#endif
        SaveObservation.Context Read()
        {
            if (point == SavePoint.Created && (index != 0 || challenge != 0 || created is null))
                return new(challenge, null, null);
            return ReadSaveContext(receiver, point != SavePoint.IslandSaveReturned, created);
        }
        bool Emit(string line)
        {
            if (!ReferenceEquals(session, Volatile.Read(ref _session))) return false;
            bool logged = TryLog(session.Log, LogLevel.Info, line);
            if (ReferenceEquals(session, Volatile.Read(ref _session))) observeCreation?.Invoke();
            return logged;
        }
        saves.Record(point, flags: flags, read: point is SavePoint.GameCallback or SavePoint.GlobalCallbackWrapper ? null : Read,
            emit: Emit, island: island);
    }

    // 管理器在启动页也可能常驻。只读两个原生后备字段，不调用可能创建替身的公开属性。
    // 零表示无管理器；null 表示不能排除替身，非零身份仅用于本轮和跨采样比较。
    private static nint? ReadManagerWithoutStubs()
    {
        var manager = NetworkBigBoss._inst;
        if (manager is null) return 0;
        var pointer = manager.Pointer;
        if (pointer == IntPtr.Zero || manager._clientCampaignStub is not null || manager._clientGlobalStub is not null)
            return null;
        return pointer;
    }

#if PROFILE_DRILL
    internal static SaveObservation.Context ReadPrivateContext() => ReadSaveContext(null, false, null);
#endif
    // 返回时普通战役字段快照。岛屿保存的三个实参由 SaveObservation 另行核验。
    private static SaveObservation.Context ReadSaveContext(GlobalSaveData? receiver, bool requireReceiver, CampaignSaveData? created)
    {
        if (ReadManagerWithoutStubs() is not { } manager) return default;
        var root = GlobalSaveData._loaded;
        if (root is null || (requireReceiver && receiver?.Pointer != root.Pointer)) return default;
        var challenge = root._currentChallenge;
        if (challenge != 0) return GlobalSaveData._loaded?.Pointer == root.Pointer && root._currentChallenge == challenge &&
            ReadManagerWithoutStubs() == manager ? new(challenge, null, null) : default;
        var target = ReadTarget(created, out var land, sampleLand: true);
        if (target is not { FirstChallenge: 0 } snapshot || snapshot.Root != root.Pointer ||
            snapshot.NetworkManager != manager || ReadManagerWithoutStubs() != manager) return default;
        if (created is not null && snapshot.Receiver != snapshot.First) return default;
        return new(0, land, snapshot with { Receiver = 0 });
    }

    private static void AfterCreate(int __0, int __1, CampaignSaveData __result, GlobalSaveData __instance)
    {
#if NATIVE_SLOT_DRILL || PRIVATE_BLOCK_DRILL
        if (KingdomThreeIslands.Core.NativeSlotDrill.ObserveDetachedCreate(__instance, __0, __1, __result)) return;
#endif
        try { ObserveCreated(__0, __1, __result, __instance); }
        catch (Exception) { }
    }

    private static void ObserveCreated(int index, int challenge, CampaignSaveData created, GlobalSaveData receiver)
    {
        Interlocked.Increment(ref _selectionRevision);
        var session = Volatile.Read(ref _session);
        if (session is null) return;
        void Diagnostics()
        {
            if (session.InstallThread == Environment.CurrentManagedThreadId)
                ObserveTarget(session, Target.Point.Create, created, index, challenge);
            Trace(SlotEvent.Create, index, challenge: challenge);
        }
        if (session.Saves is { Exhausted: false })
            ObserveSave(SavePoint.Created, receiver, challenge, created: created, index: index, observeCreation: Diagnostics);
        else Diagnostics();
    }

    // 仅比较回调现场的接收者或返回值。不能证明 current、请求归属或阻止原版写入。
    private static void ObserveTarget(ProbeSession session, Target.Point point, CampaignSaveData? receiver = null,
        int index = 0, int challenge = 0)
    {
        try
        {
            var block = Target.ReadBlock.None;
            session.Target.Observe(point, () => ReadTarget(receiver, out _, false, point == Target.Point.Apply, out block), line =>
                ReferenceEquals(session, Volatile.Read(ref _session)) && TryLog(session.Log, LogLevel.Info, line),
                index, challenge, readBlock: () => block);
        }
        catch (Exception) { }
    }

    private static Target.Snapshot? ReadTarget(CampaignSaveData? receiver) =>
        ReadTarget(receiver, out _, sampleLand: false);

    private static Target.Snapshot? ReadTarget(CampaignSaveData? receiver, Target.Point point) =>
        point == Target.Point.Apply ? ReadTarget(receiver, out _, sampleLand: false, sampleDifficulty: true) : ReadTarget(receiver);

    private static Target.Snapshot? ReadTarget(CampaignSaveData? receiver, out int? land, bool sampleLand, bool sampleDifficulty = false) =>
        ReadTarget(receiver, out land, sampleLand, sampleDifficulty, out _);

    private static Target.Snapshot? ReadTarget(CampaignSaveData? receiver, out int? land, bool sampleLand,
        bool sampleDifficulty, out Target.ReadBlock block)
    {
        land = null;
        try
        {
            var snapshot = ReadStableTarget(receiver, sampleLand, sampleDifficulty, out var sampledLand, out block);
            if (snapshot.HasValue) land = sampledLand;
            return snapshot;
        }
        catch (Exception) { block = Target.ReadBlock.ReadFailed; return null; }
    }

    private static Target.Snapshot? ReadStableTarget(CampaignSaveData? receiver, bool sampleLand, bool sampleDifficulty,
        out int? land, out Target.ReadBlock block)
    {
        land = null;
        // 原版 current 优先选择网络替身。仅观察字段，不调用可能懒创建的 getter。
        block = Target.ReadBlock.NetworkContext;
        if (ReadManagerWithoutStubs() is not { } manager) return null;
        block = Target.ReadBlock.Root;
        var root = GlobalSaveData._loaded;
        if (root is null || root.Pointer == IntPtr.Zero) return null;
        block = Target.ReadBlock.Selection;
        if (root._currentCampaign != 0 || root._currentChallenge != 0) return null;
        block = Target.ReadBlock.List;
        var list = root.campaigns;
        if (list is null || list.Pointer == IntPtr.Zero) return null;
        var version = list._version;
        var size = list._size;
        var items = list._items;
        if (size != Target.Count || items is null || items.Pointer == IntPtr.Zero || items.Length < size) return null;
        block = Target.ReadBlock.Identity;
        var first = items[0];
        if (first is null) return null;
        Span<nint> ids = stackalloc nint[Target.Count];
        ids[0] = first.Pointer;
        if (ids[0] == 0 || receiver?.Pointer == IntPtr.Zero) return null;
        // 后槽只取身份。零仅表示空引用，包装器不同也可能指向同一原生对象。
        for (int i = 1; i < size; i++)
        {
            var row = items[i];
            ids[i] = row?.Pointer ?? IntPtr.Zero;
            if ((row is not null && ids[i] == 0) || ids[i] == ids[0]) return null;
        }
        var snapshot = new Target.Snapshot(root.Pointer, list.Pointer, items.Pointer, version, ids[0],
            receiver?.Pointer ?? IntPtr.Zero, root._currentCampaign, root._currentChallenge, size, items.Length,
            first.challengeId, receiver?.challengeId ?? 0,
            new(ids[1], ids[2], ids[3], ids[4], ids[5], ids[6], ids[7], ids[8], ids[9]), NetworkManager: manager);
        block = Target.ReadBlock.Campaign;
        if (snapshot is not { Index: 0, Challenge: 0, FirstChallenge: 0, ReceiverChallenge: 0 }) return null;
        block = Target.ReadBlock.Recheck;
        if (sampleDifficulty && receiver is not null && snapshot.Receiver == snapshot.First)
        {
            var level = (int)first.difficultyLevel;
            if (level is >= 0 and <= 4 && (int)receiver.difficultyLevel == level)
                snapshot = snapshot with { ApplyDifficulty = level };
        }
        if (sampleLand) land = first.currentLand;
        if ((sampleLand && first.currentLand != land) || first.challengeId != 0 || (receiver?.challengeId ?? 0) != 0)
            return null;
        for (int i = size - 1; i >= 0; i--)
        {
            var row = items[i];
            if (row is null ? ids[i] != 0 : ids[i] == 0 || row.Pointer != ids[i]) return null;
        }
        if (snapshot.ApplyDifficulty is int difficulty &&
            (receiver?.Pointer != snapshot.First || (int)receiver.difficultyLevel != difficulty ||
             (int)first.difficultyLevel != difficulty)) return null;
        if (list._version != version || list._size != size ||
            list._items?.Pointer != snapshot.Items || root.campaigns?.Pointer != snapshot.List ||
            root._currentCampaign != 0 || root._currentChallenge != 0 || GlobalSaveData._loaded?.Pointer != snapshot.Root ||
            ReadManagerWithoutStubs() != manager)
            return null;
        block = Target.ReadBlock.None;
        return snapshot;
    }

    private static void Trace(SlotEvent kind, int? index, UI.SaveSlotsMenu? menu = null, int? challenge = null)
    {
        var session = Volatile.Read(ref _session);
        if (session is null) return;
        // 返回和重选同一槽可能不触发 currentCampaign setter。先作废选择，
        // 即使采样预算耗尽、读取菜单结果失败或保存观察关闭也要生效。
        if (kind is SlotEvent.Load or SlotEvent.Start or SlotEvent.Restart or SlotEvent.Back)
        {
            Interlocked.Increment(ref _selectionRevision);
            session.Saves?.Invalidate();
        }
        try
        {
            session.Trace.Record(kind, index, challenge, () =>
            {
                if (menu == null) return null;
                var result = menu.Result;
                return ((int)result.ResultState, result.CampaignIndex);
            }, line =>
            {
                if (ReferenceEquals(session, Volatile.Read(ref _session)))
                    TryLog(session.Log, LogLevel.Info, line);
            });
        }
        catch (Exception) { /* 不传播异常或记录原生异常内容。 */ }
    }

    private static void ObserveSetup(SaveDataPanel __instance, int __0)
    {
        var session = Volatile.Read(ref _session);
        if (session is null) return;

        try
        {
            session.SetupArgs.Record(__instance.Pointer, __0, () =>
            {
                var parent = __instance.parentMenu;
                return parent == null ? null : (parent.Pointer, __instance.GetInstanceID());
            });
        }
        catch (Exception) { /* 读取失败时，已失效的关联不恢复。 */ }

        // 日志分桶与实例关联独立，入参不是已确认的 UI 槽位。
        SampleState state;
        lock (session.Slots)
        {
            if (session.Slots.TryGetValue(__0, out var existing)) state = existing;
            else
            {
                if (session.Slots.Count >= MaxSlotSamples) return;
                session.Slots.Add(__0, state = new SampleState(SlotTrace.Limit));
            }
        }
        Observe(session, state, "SaveDataPanel.Setup", () => ReadSlotPanel(__instance, __0));
    }

#if NATIVE_SLOT_DRILL || PROFILE_DRILL
    internal static bool MatchesSetup(UI.SaveSlotsMenu owner, SaveDataPanel panel, int index) =>
        owner != null && panel != null && panel.parentMenu?.Pointer == owner.Pointer &&
        panel._slotIndex == index && Volatile.Read(ref _session)?.SetupArgs.Find(
            panel.Pointer, owner.Pointer, panel.GetInstanceID()) == index;
#endif

#if PROFILE_DRILL
    internal static long MenuBatch(UI.SaveSlotsMenu menu) =>
        Volatile.Read(ref _session)?.SetupArgs.BeginSample(menu.Pointer) ?? 0;
#endif

    internal static string ReadSlotMenu(UI.SaveSlotsMenu menu, ref int remainingPanels)
    {
        var revision = SelectionRevision;
        var setupArgs = Volatile.Read(ref _session)?.SetupArgs;
        var owner = menu.Pointer;
        // Setup 可能先于菜单打开；关闭/隐藏不代表同一面板实例的 Setup 失效。
        var candidate = MenuProbeSnapshot.TryReadViewport(menu, out var viewport, out var status, out _);
        if (!candidate) return $"slot list candidate status={status}; {SlotEvidenceLimit}";
        try
        {
            if (setupArgs == null || owner == IntPtr.Zero) return UnknownPanels("noOwner");
            var batch = setupArgs.BeginSample(owner);
            var panels = menu._saveDataPanels;
            var description = DescribePanels(panels?.Count, ref remainingPanels, owner, i =>
            {
                var panel = panels![i];
                if (panel == null) return null;
                var parent = panel.parentMenu;
                return (parent == null ? IntPtr.Zero : parent.Pointer, () =>
                {
                    var visible = MenuProbeSnapshot.TryReadSlot(panel, viewport, out var text, out var clipped);
                    if (visible != true) return (visible, clipped, null, null, null);
                    var setup = setupArgs?.Find(panel.Pointer, owner, panel.GetInstanceID());
                    return (true, false, text, panel._slotIndex, setup);
                });
            });
            // 选择版本只用来排除跨操作的样本，即使事件日志已耗尽也要检查。
            return revision == SelectionRevision && ReferenceEquals(setupArgs, Volatile.Read(ref _session)?.SetupArgs) &&
                setupArgs.Current(owner, batch)
                ? FormattableString.Invariant($"selectionRevision={revision}; panelBatch={batch}; {description}")
                : UnknownPanels("selectionChanged");
        }
        catch (Exception) { return UnknownPanels("readFailed"); }
    }

    private static string UnknownPanels(string reason) =>
        $"slot list candidate under visibility checks; list={reason}; panelsTotal=unknown; panelsInspected=0; truncated=unknown; {SlotEvidenceLimit}";

    // 索引只描述本次检查的列表前缀。未通过检查（含视口外）不说明槽位存在性或内容。
    private static string DescribePanels(int? total, ref int remainingPanels, IntPtr owner,
        Func<int, (IntPtr parent, Func<(bool? visible, bool clipped, string? text, int? slotIndex, int? setup)> inspect)?> read)
    {
        if (total is null or < 0) return UnknownPanels("unknown");
        var count = Math.Min(total.Value, Math.Clamp(remainingPanels, 0, MaxSlotSamples));
        remainingPanels -= count;
        // 最多 32 条固定字段、Int32 和白名单标签；仅单次 DescribePanels 结果小于 4096 字符，不限制聚合日志。
        static string Number(int? value) => value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unknown";
        var visible = new List<int>();
        var rejected = new List<int>();
        var clipped = new List<int>();
        var nullPanels = new List<int>();
        var unknown = new List<int>();
        var failed = new List<int>();
        var samples = new List<string>();
        for (var i = 0; i < count; i++)
        {
            try
            {
                if (read(i) is not { } panel) { nullPanels.Add(i); continue; }
                if (owner == IntPtr.Zero || panel.parent != owner) { unknown.Add(i); continue; }
                var item = panel.inspect();
                if (item.visible is null) { unknown.Add(i); continue; }
                if (item.clipped) { clipped.Add(i); continue; }
                if (!item.visible.Value) { rejected.Add(i); continue; }
                visible.Add(i);
                samples.Add($"[listIndex={i}, panelSlotIndex={Number(item.slotIndex)}, " +
                    $"sameInstanceSetupArg={Number(item.setup)}, slotLabel={SlotNumber(item.text)}]");
            }
            catch (Exception) { failed.Add(i); }
        }
        return $"slot label candidates under visibility checks={(samples.Count == 0 ? "unknown" : string.Join(" ", samples))}; " +
            $"panelsTotal={total}; panelsInspected={count}/{total}; truncated={count < total}; " +
            $"visibilityPassedIndices=[{string.Join(",", visible)}]; visibilityNotPassed=[{string.Join(",", rejected)}]; " +
            $"nullPanelIndices=[{string.Join(",", nullPanels)}]; unknownIndices=[{string.Join(",", unknown)}]; " +
            $"readFailedIndices=[{string.Join(",", failed)}]; clippedIndices=[{string.Join(",", clipped)}]; {SlotEvidenceLimit}";
    }

    internal static string SlotNumber(string? text) => text switch
    {
        "Save Slot 1" => "1", "Save Slot 2" => "2", "Save Slot 3" => "3",
        "Save Slot 4" => "4", "Save Slot 5" => "5", "Save Slot 6" => "6",
        "Save Slot 7" => "7", "Save Slot 8" => "8", "Save Slot 9" => "9",
        "Save Slot 10" => "10", _ => "unknown"
    };

    private static string ReadSlotPanel(SaveDataPanel panel, int slotIndex)
    {
        var parent = panel.parentMenu;
        var listIndex = parent == null ? -1 : parent._saveDataPanels?.IndexOf(panel) ?? -1;
        var label = panel.SlotNum;
        var component = label == null ? null : label.TextComponent;
        var text = component == null ? null : component.text;
        if (string.IsNullOrWhiteSpace(text)) text = label == null ? null : label.currentTextValue;
        var labelObservation = SlotNumber(text);
        var missingPanel = listIndex < 0 ? " (panel not found in parent list at Setup)" : "";

        var observation = labelObservation == "1" && slotIndex >= 0 && slotIndex == listIndex &&
            panel._slotIndex == slotIndex ? ReadFirstPanelElement(slotIndex) : "unknown";
        // Setup 只观察界面，不由位置或文本推断持久化路由。
        return $"slotIndex={slotIndex}; panelSlotIndex={panel._slotIndex}; listIndex={listIndex}{missingPanel}; " +
            $"slotLabel={labelObservation}; panelActiveInHierarchy={panel.gameObject.activeInHierarchy}; " +
            $"textActiveAndEnabled={component != null && component.isActiveAndEnabled}; firstPanelElement={observation}; {SlotEvidenceLimit}";
    }

    // ResetUI 已查询过列表。只读现有字段；缺项、空引用和已验证空槽是不同概念。
    private static string ReadFirstPanelElement(int index)
    {
        try
        {
            var global = GlobalSaveData._loaded;
            var list = global?.campaigns;
            if (list is null || index < 0) return "unknown";
            var version = list._version;
            var count = list._size;
            var items = list._items;
            if (items is null || count < 0 || count > items.Length) return "unknown";
            var result = index >= count ? "outside-list" : items[index] is null ? "null-reference" : "present";
            if (list._version != version || list._size != count || global!.campaigns?.Pointer != list.Pointer ||
                GlobalSaveData._loaded?.Pointer != global.Pointer) return "unknown";
            return result;
        }
        catch (Exception) { return "unknown"; }
    }

    internal static string DifficultyLabel(string? text) => text switch
    {
        "和平" => "和平", "容易" => "容易", "正常" => "正常", "艰难" => "艰难", "诅咒" => "诅咒",
        "Peaceful" => "Peaceful", "Easy" => "Easy", "Normal" => "Normal", "Hard" => "Hard",
        "VeryHard" => "VeryHard", "Cursed" => "Cursed",
        _ => "unknown"
    };

    private static string ReadMenuDifficulty(BiomeSelect menu)
    {
        var selected = menu._selectedDifficultyIndex;
        var activeIndex = menu._activeDifficultySelectorIndex;
        var selectors = menu._difficultySelectorsList;
        var observation = $"selectedDifficulty={selected} (index={(int)selected}); ";
        const string unconfirmed = "Label mapping unconfirmed";
        if (selectors is null || activeIndex < 0 || activeIndex >= selectors.Count)
            return observation + unconfirmed + " (active selector unavailable).";

        var selector = selectors[activeIndex];
        if (selector == null) return observation + unconfirmed + " (active selector unavailable).";
        var selectorId = selector.DifficultyIndex;
        observation += $"activeSelectorId={(int)selectorId}; ";
        if (selectorId != selected) return observation + unconfirmed + " (IDs do not match).";

        var labels = selector._difficultyTexts;
        UnityEngine.UI.Text? activeLabel = null;
        if (labels is not null)
        {
            for (var i = 0; i < labels.Count; i++)
            {
                var label = labels[i];
                if (label == null || !label.isActiveAndEnabled) continue;
                if (activeLabel != null) return observation + unconfirmed + " (multiple active labels).";
                activeLabel = label;
            }
        }
        var safeLabel = DifficultyLabel(activeLabel == null ? null : activeLabel.text);
        return observation + $"activeLabel={safeLabel}; {unconfirmed} (same-frame text may lag animation).";
    }

    private static void Observe(ProbeSession session, SampleState state, string source, Func<string?> read)
    {
        bool Active() => ReferenceEquals(session, Volatile.Read(ref _session));
        state.Observe(() => Active() ? read() : null,
            sample => Active() && TryLog(session.Log, LogLevel.Info, $"Phase 0 {source} snapshot: {sample}"),
            () => { if (Active()) TryLog(session.Log, LogLevel.Warning, $"Phase 0 {source} probe failed"); });
    }

    private sealed class ProbeSession(ManualLogSource log, SaveObservation? saves)
    {
#if LEVEL_OBSERVATION
        internal readonly LevelTimeline Timeline = new();
#endif
        internal readonly int InstallThread = Environment.CurrentManagedThreadId;
        internal readonly ManualLogSource Log = log;
        internal readonly SampleState Menu = new();
        internal readonly Dictionary<int, SampleState> Slots = new();
        internal readonly Target Target = new();
        internal readonly ProbeSampling.Structure Structure = new();
        internal readonly SaveObservation? Saves = saves;
        internal readonly SlotTrace Trace = new();
        internal readonly SetupArgCache SetupArgs = new();
    }

    private sealed class SetupArgCache
    {
        private readonly Dictionary<IntPtr, (IntPtr Owner, int Id, int Arg)> _entries = new();
        private long _revision;
        private IntPtr _sampleOwner;
        private long _batch;

        // A new Setup (even with the same slot argument), or a different menu, breaks scroll continuity.
        // Keep this separate from the selection revision: a read-only panel rebuild is not a user action.
        internal long BeginSample(IntPtr owner)
        {
            lock (_entries)
            {
                if (_sampleOwner != owner) { _sampleOwner = owner; _batch++; }
                return _batch;
            }
        }

        internal bool Current(IntPtr owner, long batch)
        {
            lock (_entries) return _sampleOwner == owner && _batch == batch;
        }

        internal void Record(IntPtr panel, int arg, Func<(IntPtr Owner, int Id)?> readIdentity)
        {
            long revision;
            lock (_entries)
            {
                _entries.Remove(panel);
                revision = ++_revision;
                _batch++;
            }
            var identity = readIdentity();
            if (panel == IntPtr.Zero || identity is not { } key || key.Owner == IntPtr.Zero) return;
            lock (_entries)
            {
                if (revision != _revision) return;
                if (_entries.Count >= MaxSlotSamples) _entries.Remove(_entries.Keys.First());
                _entries[panel] = (key.Owner, key.Id, arg);
            }
        }

        internal int? Find(IntPtr panel, IntPtr owner, int id)
        {
            lock (_entries)
                return _entries.TryGetValue(panel, out var entry) && entry.Owner == owner && entry.Id == id ? entry.Arg : null;
        }

    }
}

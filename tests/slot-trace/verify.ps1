param(
    [ValidateNotNullOrEmpty()][string]$GameDir = 'C:/Program Files (x86)/Steam/steamapps/common/Kingdom Two Crowns',
    [switch]$TestsOnly
)
$ErrorActionPreference = 'Stop'
$dotnet = "$HOME/.dotnet-sdk-8/dotnet.exe"
foreach ($hudTest in 'campaign-hud/Layout','hud-population/Population','hud-context/Context','hud-cooldowns/Cooldowns','hud-device/Device','hud-input/Inputs') {
    & $dotnet run --project "$PSScriptRoot/../$hudTest.csproj" -c Release
    if ($LASTEXITCODE) { throw "$hudTest tests" }
}
if ($TestsOnly) {
    & $dotnet run --project "$PSScriptRoot/../hud-landmarks/Landmarks.csproj" -c Release
    if ($LASTEXITCODE) { throw 'landmark tests' }
} else {
    & "$PSScriptRoot/../hud-landmarks/verify.ps1" -GameDir $GameDir -Dotnet $dotnet
    & $dotnet build "$PSScriptRoot/../../src/CampaignHud/KingdomCampaignHud.csproj" -c Release "-p:GameDir=$GameDir"
    if ($LASTEXITCODE) { throw 'campaign HUD build' }
    & "$PSScriptRoot/../campaign-hud/readonly.ps1" -GameDir $GameDir
}
& $dotnet run --project "$PSScriptRoot/../five-island-controls/Controls.csproj" -c Release
if ($LASTEXITCODE) { throw 'five-island input tests' }
& $dotnet run --project "$PSScriptRoot/../five-island-voyage/Voyage.csproj" -c Release
if ($LASTEXITCODE) { throw 'five-island voyage and map tests' }
& $dotnet run --project "$PSScriptRoot/../island-survey/Survey.csproj" -c Release
if ($LASTEXITCODE) { throw 'active island survey tests' }
& $dotnet run --project "$PSScriptRoot/../first-slot-request/Request.csproj" -c Release
if ($LASTEXITCODE) { throw 'first-slot request and panel evidence tests' }
& $dotnet run --project "$PSScriptRoot/../first-slot-autosave/Autosave.csproj" -c Release
if ($LASTEXITCODE) { throw 'first-slot autosave tests' }
foreach ($privateMode in 'false','true') {
    & $dotnet run --project "$PSScriptRoot/../carousel-runtime/Carousel.csproj" -c Release "-p:Private=$privateMode"
    if ($LASTEXITCODE) { throw "carousel tests private=$privateMode" }
}
foreach ($project in 'generation/Generation','chests/Chests','artifacts/Artifacts','artifact-checkpoint/Evidence','runtime-store/Store','travel/Travel','waves-runtime/Waves','player-runtime/Player','rulers-runtime/Rulers') {
    & $dotnet run --project "$PSScriptRoot/../$project.csproj" -c Release
    if ($LASTEXITCODE) { throw "$project tests" }
}
& node.exe "$PSScriptRoot/../first-slot-recovery/checkpoint-test.mjs"
if ($LASTEXITCODE) { throw 'private checkpoint tests' }
& "$PSScriptRoot/../first-island-launcher/versions.ps1"
& "$PSScriptRoot/../first-island-launcher/after-exit.ps1"
& $dotnet run --project "$PSScriptRoot/../artifact-host/Host.csproj" -c Release
if ($LASTEXITCODE) { throw 'Artifact host tests' }
& $dotnet run --project "$PSScriptRoot/../hammer-runtime/Hammer.csproj" -c Release
if ($LASTEXITCODE) { throw 'Hammer event tests' }
& $dotnet run --project "$PSScriptRoot/../hammer/Cast.csproj" -c Release
if ($LASTEXITCODE) { throw 'Hammer cast tests' }
& $dotnet run --project "$PSScriptRoot/../ra-cargo/RaCargo.csproj" -c Release
if ($LASTEXITCODE) { throw 'Ra cargo tests' }
& $dotnet run --project "$PSScriptRoot/../ra-cargo-progress/CargoProgress.csproj" -c Release
if ($LASTEXITCODE) { throw 'Ra cargo transition tests' }
& $dotnet run --project "$PSScriptRoot/../winter/Winter.csproj" -c Release
if ($LASTEXITCODE) { throw 'Winter landmark tests' }
if (!$TestsOnly) {
    & "$PSScriptRoot/../winter/metadata.ps1" -GameDir $GameDir
    & node.exe "$PSScriptRoot/../winter/verify-assets.cjs" "$GameDir/KingdomTwoCrowns_Data"
    if ($LASTEXITCODE) { throw 'Winter resource tests' }
}
& $dotnet run --project "$PSScriptRoot/../thor-puzzle/ThorPuzzle.csproj" -c Release
if ($LASTEXITCODE) { throw 'Thor puzzle evidence tests' }
if (!$TestsOnly) { & "$PSScriptRoot/../thor-puzzle/metadata.ps1" -GameDir $GameDir }
& $dotnet run --project "$PSScriptRoot/../ra-site/RaSite.csproj" -c Release
if ($LASTEXITCODE) { throw 'FreeRa site tests' }
& $dotnet run --project "$PSScriptRoot/../artifacts/Artifacts.csproj" -c Release -p:RaSiteDrill=true
if ($LASTEXITCODE) { throw 'FreeRa placement tests' }
if (!$TestsOnly) {
    & "$PSScriptRoot/../ra-site/cargo-metadata.ps1" -GameDir $GameDir
    & node.exe "$PSScriptRoot/../ra-site/verify-assets.cjs" "$GameDir/KingdomTwoCrowns_Data"
    if ($LASTEXITCODE) { throw 'FreeRa resource tests' }
    & node.exe "$PSScriptRoot/../island-survey/verify-assets.cjs" "$GameDir/KingdomTwoCrowns_Data"
    if ($LASTEXITCODE) { throw 'Forest layer resource tests' }
    & $dotnet build "$PSScriptRoot/../artifact-checkpoint/Evidence.csproj" -c Release "-p:GameDir=$GameDir" -warnaserror
    if ($LASTEXITCODE) { throw 'Artifact interop tests' }
    & $dotnet build "$PSScriptRoot/../artifacts/Artifacts.csproj" -c Release "-p:GameDir=$GameDir" -p:RaSiteDrill=true -warnaserror
    if ($LASTEXITCODE) { throw 'FreeRa placement interop tests' }
}
& node.exe "$PSScriptRoot/../global-audit/audit.mjs" --self-test
if ($LASTEXITCODE) { throw 'archive comparison tests' }
& $dotnet run --project "$PSScriptRoot/../wave-observation/Tests.csproj" -c Release
if ($LASTEXITCODE) { throw 'wave observation tests' }
if ($TestsOnly) {
    & $dotnet run --project "$PSScriptRoot/SlotTrace.Tests.csproj" -c Release
    if ($LASTEXITCODE) { throw 'slot-trace tests' }
    return
}
foreach ($dir in @($GameDir, "$GameDir/BepInEx/core", "$GameDir/BepInEx/interop")) {
    if (!(Test-Path -LiteralPath $dir -PathType Container)) { throw "Missing directory: $dir" }
}
$game = (Resolve-Path -LiteralPath $GameDir).Path
foreach ($file in @($dotnet, "$game/BepInEx/core/Mono.Cecil.dll", "$game/BepInEx/interop/Assembly-CSharp.dll")) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing dependency: $file" }
}
Set-Location "$PSScriptRoot/../.."
& $dotnet build tests/slot-trace/SlotTrace.Tests.csproj -c Release
if ($LASTEXITCODE) { throw 'test build' }
& $dotnet build KingdomThreeIslands.csproj -c Release "-p:GameDir=$game"
if ($LASTEXITCODE) { throw 'plugin build' }
& $dotnet build KingdomThreeIslands.csproj -c Release "-p:GameDir=$game" -p:PrivateBlockDrill=true -warnaserror
if ($LASTEXITCODE) { throw 'private campaign build' }
& $dotnet run --project tests/slot-pairing/Pairing.csproj -c Release -- test
if ($LASTEXITCODE) { throw 'pairing tests' }
Add-Type -Path "$game/BepInEx/core/Mono.Cecil.dll"
$dll = 'bin/Release/net6.0/KingdomThreeIslands.dll'
$tests = 'tests/slot-trace/bin/Release/net8.0/SlotTrace.Tests.dll'
foreach ($artifact in @($dll, $tests)) {
    if (!(Test-Path -LiteralPath $artifact -PathType Leaf)) { throw "Missing artifact: $artifact" }
    $path = (Resolve-Path -LiteralPath $artifact).Path
    $name = [Reflection.AssemblyName]::GetAssemblyName($path).Name
    if ($name -ne [IO.Path]::GetFileNameWithoutExtension($path)) { throw "Unexpected assembly: $name" }
    Write-Output "$path SHA256=$((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash)"
}
& $dotnet $tests $dll
if ($LASTEXITCODE) { throw 'offline tests' }
$asm = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path $dll).Path)
try {
    $module = $asm.MainModule
    $expected = 'Plugin PluginInfo FiveIslandCarousel FiveIslandPreviewLifetime FiveIslandFirstSlotEntry FiveIslandEntryPage FiveIslandPreviewSession FiveIslandEntryFlow CampaignProbePatches StorageBackend MenuProbeSnapshot Phase0ProbeDriver ProbeSampling SlotPairing SlotEvent SlotTrace SaveObservation' -split ' '
    $expected += 'FiveIslandVoyage','FiveIslandLayout','FiveIslandRoutePreview','FiveIslandControls','FiveIslandInputPreview','FiveIslandWaveBudget'
    $expected += 'CampaignContent','CampaignRules','CampaignLayout','PlacementPlanner','TemplateRegistry','SiteInventory','BlockInventory'
    $actual = @($module.Types | Where-Object Namespace -like 'KingdomThreeIslands*' | ForEach-Object Name)
    if (Compare-Object $expected $actual) { throw "unexpected runtime types: $actual" }
    if ($module.GetTypeReferences().FullName -match '^HarmonyLib.HarmonyPatch') { throw 'patch attributes present' }
    $calls = @($module.GetTypes() | ForEach-Object { $_.Methods } | Where-Object HasBody | ForEach-Object {
        $method = $_
        foreach ($i in $method.Body.Instructions) {
            if ($i.Operand -is [Mono.Cecil.MethodReference] -and $i.Operand.FullName -match 'HarmonyLib.Harmony::(Patch|CreateAndPatch|CreateClassProcessor)') {
                "$($method.DeclaringType.Name).$($method.Name):$($i.Operand.Name)"
            }
        }
    })
    if ((($calls | Sort-Object) -join ',') -ne 'CampaignProbePatches.Install:Patch,FiveIslandCarousel.Install:Patch,FiveIslandPreviewLifetime.Install:Patch') { throw "registrations: $calls" }
    $driver = $module.GetType('KingdomThreeIslands.Core.Phase0ProbeDriver')
    $reads = @{}
    foreach ($name in 'ReadDifficultyRules','FormatRules','ReadDifficultyScreen','ObserveDifficulty') {
        $method = $driver.Methods | Where-Object Name -eq $name
        if (!$method.HasBody) { throw "missing $name" }
        $reads[$name] = @($method.Body.Instructions | ForEach-Object {
            if ($_.Operand -is [Mono.Cecil.MethodReference]) {
                $ref = $_.Operand
                if ($ref.Name -cmatch '^set_|^get_(difficultyName|text|Inst|difficultyLevels)$' -or $ref.DeclaringType.Name -match 'Save') { throw "unexpected T05b access: $ref" }
                $ref.Name
            }
        })
    }
    $fields = 'difficultyMultiplier difficultyMultiplierBosses difficultyMultiplierBBBCrushers retaliationMultiplier portalDefenseMultiplier eventMultiplier portalHealthAddition levelSizeAddition maskedTrollHealthAddition BerryBushCount FallingStoneToughTrollChance BBBDefenseCooldown allowAchievements' -split ' '
    if (Compare-Object ($fields | ForEach-Object { "get_$_" }) ($reads.FormatRules -match '^get_') -CaseSensitive) { throw 'T05b rule fields' }
    $rules = $reads.ReadDifficultyRules
    if ((($rules -match '^get_') -join ',') -cne 'get_inst,get__difficultyLevels_k__BackingField,get_difficultyLevel,get_difficultyLevel,get_difficultyLevel' -or
        ($rules -eq 'TryGetValue').Count -ne 3 -or ($rules -eq 'FormatRules').Count -ne 3) { throw 'T05b backing dictionary' }
    foreach ($check in 'get_isActiveAndEnabled','get__isShown','get__activeScreen','get__difficultySelectScreen','get_activeInHierarchy','get__selectedDifficultyIndex') {
        if ($check -notin $reads.ReadDifficultyScreen) { throw "T05b screen missing $check" }
    }
    if ($method.Body.ExceptionHandlers[0].CatchType.FullName -ne 'System.Exception') { throw 'T05b exception isolation' }
    Write-Output 'T05b IL: backing dictionary, 3 rule reads, 12 values + achievements, screen guards, exception isolation'
    $probe = $module.GetType('KingdomThreeIslands.Patches.CampaignProbePatches')
    $sample = $probe.Methods | Where-Object Name -eq 'ReadFirstPanelElement'
    if (!$sample.HasBody -or $sample.Body.ExceptionHandlers[0].CatchType.FullName -ne 'System.Exception') {
        throw 'Missing first-panel reader or exception isolation'
    }
    $allowed = 'get__loaded get_campaigns get__version get__size get__items get_Length get_Item get_Pointer .ctor get_HasValue GetValueOrDefault op_Equality op_Inequality' -split ' '
    $access = @($sample.Body.Instructions | ForEach-Object {
        if ($_.OpCode.Name -match '^(stfld|stsfld|stelem|stind|calli)') { throw "Unexpected first-panel instruction: $_" }
        if ($_.Operand -is [Mono.Cecil.MethodReference]) {
            $ref = $_.Operand
            if ($ref.Name -cnotin $allowed -or ($ref.Name -ceq '.ctor' -and $ref.DeclaringType.Name -ne 'Nullable`1')) {
                throw "Unexpected first-panel call: $ref"
            }
            $ref.Name
        }
    })
    foreach ($getter in 'get__loaded','get_campaigns','get__version','get__size','get__items','get_Length','get_Item') {
        if ($getter -cnotin $access) { throw "Missing first-panel read: $getter" }
    }
    Write-Output 'First-panel IL: existing list only, bounded element read, exception isolation'
    $structure = $probe.Methods | Where-Object Name -eq 'ReadStructure'
    $access = @($structure.Body.Instructions | ForEach-Object {
        if ($_.OpCode.Name -match '^(stfld|stsfld|stind|calli)' -or ($_.OpCode.Name -like 'stelem*' -and $_.OpCode.Name -ne 'stelem.i')) { throw "Unexpected structure instruction: $_" }
        if ($_.Operand -is [Mono.Cecil.MethodReference]) {
            $ref = $_.Operand
            if ($ref.Name -cnotin ($allowed + @('Describe','op_Implicit')) -or ($ref.Name -ceq '.ctor' -and $ref.DeclaringType.Name -ne 'Nullable`1')) { throw "Unexpected structure access: $ref" }
            $ref.Name
        }
    })
    foreach ($name in 'get__loaded','get_campaigns','get__version','get__size','get__items') {
        if (@($access -ceq $name).Count -lt 2) { throw "Missing stability check: $name" }
    }
    foreach ($name in 'get_Length','get_Item','get_Pointer','Describe') {
        if ($name -cnotin $access) { throw "Missing structure read: $name" }
    }
    $reader = $probe.Methods | Where-Object Name -eq 'ReadPairRows'
    $pairCalls = @($reader.Body.Instructions | ForEach-Object {
        if ($_.OpCode.Name -match '^(stfld|stsfld|stind|calli)') { throw 'pairing store' }
        if ($_.Operand -is [Mono.Cecil.MethodReference]) {
            $ref = $_.Operand
            if ($ref.Name -cnotin ($allowed + @('get_realStartDateTime','get_biomeIndex','get_challengeId')) -or
                ($ref.Name -eq '.ctor' -and $ref.DeclaringType.Name -notin 'Nullable`1','Row')) { throw "pairing access: $ref" }
            $ref.Name
        }
    })
    foreach ($name in 'get__loaded','get_campaigns','get__version','get__size','get__items') {
        if (@($pairCalls -ceq $name).Count -lt 2) { throw "pair stability: $name" }
    }
    foreach ($name in 'get_Item','get_Pointer','get_realStartDateTime','get_biomeIndex','get_challengeId') {
        if ($name -cnotin $pairCalls) { throw "pair projection: $name" }
    }
    foreach ($type in $module.GetTypes() | Where-Object FullName -like 'KingdomThreeIslands.Core.SlotPairing*') {
        foreach ($i in ($type.Methods | Where-Object HasBody | ForEach-Object { $_.Body.Instructions })) {
            if ($i.Operand -is [Mono.Cecil.MethodReference] -and $i.Operand.DeclaringType.FullName -match 'Unity|SaveData|System.IO.(File|Directory|Compression)|Logger|Console|Harmony') { throw 'unexpected pairing dependency' }
        }
    }
    foreach ($pair in @('AfterSwitch:MarkUsed','ObserveStructure:Tick','ObserveStructure:ReadMarkedStructure','ReadMarkedStructure:ReadStructure','ReadMarkedStructure:Once','ReadMarkedStructure:ReadPairRows','Update:ObserveStructure','ObserveDifficulty:Observe','ObserveSetup:Observe')) {
        $caller,$callee = $pair.Split(':')
        $body = @($probe.Methods + $driver.Methods | Where-Object Name -eq $caller | ForEach-Object { $_.Body.Instructions })
        if ($callee -notin $body.Operand.Name) { throw "Missing sampling path: $pair" }
    }
    Write-Output 'Campaign memory IL: switch marker, driver tick, bounded field reads and stability checks'
    $callbacks = @($probe.Methods | Where-Object Name -like 'After*')
    $original = 'AfterApplyToScene AfterChangeSelectedDifficulty AfterSaveDataPanelSetup AfterLoad AfterStart AfterRestart AfterBack AfterSwitch AfterCreate' -split ' '
    $save = 'AfterIslandSave AfterSaveReturned AfterGameCallback AfterGlobalCallbackWrapper' -split ' '
    if ($probe.Methods.Body.Instructions.Operand -ccontains 'SerializeObjects') { throw 'unsafe Nullable hook' }
    if (Compare-Object ($original + $save) $callbacks.Name -CaseSensitive) { throw 'unexpected callbacks' }
    foreach ($m in $callbacks) {
        $h = $m.Body.ExceptionHandlers[0]
        if ($h.CatchType.FullName -ne 'System.Exception' -or $h.TryStart.Offset -ne 0) { throw $m.Name }
        foreach ($i in $m.Body.Instructions) {
            if ($i.Offset -ge $h.TryEnd.Offset -and $i.OpCode.Name -notin 'pop','leave','leave.s','ret','nop') { throw "$($m.Name): $i" }
        }
    }
    $interop = [Mono.Cecil.ModuleDefinition]::ReadModule("$game/BepInEx/interop/Assembly-CSharp.dll")
    try {
        # The public client accessors may initialize a stub. Only use the three field wrappers.
        $manager = $interop.GetType('NetworkBigBoss')
        $fields = '_inst','_clientCampaignStub','_clientGlobalStub'
        $guard = $probe.Methods | Where-Object Name -ceq 'ReadManagerWithoutStubs'
        $access = @($guard.Body.Instructions | Where-Object { $_.Operand.DeclaringType.FullName -ceq 'NetworkBigBoss' } | ForEach-Object { $_.Operand.Name })
        if (($access -join ',') -cne (($fields | ForEach-Object { "get_$_" }) -join ',')) { throw 'unexpected network access' }
        foreach ($field in $fields) {
            $getter = ($manager.Properties | Where-Object Name -ceq $field).GetMethod
            $members = @($getter.Body.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.MemberReference] } | ForEach-Object { $_.Operand.Name })
            $expected = if ($field -ceq '_inst') { "NativeFieldInfoPtr_$field,il2cpp_field_static_get_value,Get" }
                        else { "Il2CppObjectBaseToPtrNotNull,NativeFieldInfoPtr_$field,il2cpp_field_get_offset,Get" }
            if (($members -join ',') -cne $expected) { throw "unexpected network field wrapper: $field" }
        }
        Write-Output 'Network guard IL: direct manager and campaign/global stub fields only'
        $tokens = switch ($interop.Mvid.ToString()) {
            'd964f0cf-e7b4-4161-8518-7b10090e5858' { 0x06008070,0x06007ffd,0x0600e402,0x06010626 }
            default { throw 'unverified save interop version' }
        }
        $signatures = @(
            'System.Void IslandSaveData::Save(System.Int32,System.Int32,System.Int32)',
            'System.Void GlobalSaveData::SaveAsync(Il2CppSystem.Action`1<Coatsink.Common.SaveLoadResult>)',
            'System.Void Game/__c::__Run_b__124_8(Coatsink.Common.SaveLoadResult)',
            'System.Void GlobalSaveData/__c__DisplayClass90_0::_SaveAsync_b__0(Coatsink.Common.SaveLoadResult)'
        )
        for ($index = 0; $index -lt $signatures.Count; $index++) {
            $target = $interop.LookupToken([int]$tokens[$index])
            if ($target.FullName -cne $signatures[$index] -or $target.IsStatic -ne ($index -eq 0) -or
                $target.HasGenericParameters) { throw "unexpected save binding $index" }
        }
        Write-Output "Save interop: $($interop.Mvid), four matching method tokens and signatures"
        $bindings = @{
            0x0600515E = 'System.Void MapTimelineMenu::OnButtonConfirm()'
            0x06005159 = 'System.Void MapTimelineMenu::OnButtonClose()'
            0x0600394A = 'System.Void Game::SailAway(SailAwayGroup,Il2CppSystem.Nullable`1<System.Int32>)'
            0x06003133 = 'System.Void EraUpgradeBuilding::Start()'
            0x06001D8C = 'System.Void CliffPortalState::DestroyCave()'
            0x06001D8A = 'System.Boolean CliffPortalState::ShouldDeferGreedDefeat()'
            0x06007E78 = 'System.Void CampaignSaveData::SetSecuredIsland(System.Int32,System.Boolean)'
            0x0600394C = 'System.Void Game::DefeatGreed(System.Boolean,System.Single)'
            0x06005154 = 'System.Void MapTimelineMenu::UpdateLands(CampaignSaveData/ReignInfo)'
            0x06002FFC = 'System.Boolean EnemyManager::SpawnWave(Wave,System.Int32,System.Int32,System.Int32,Side,System.Boolean)'
            0x0600681E = 'System.Void Player::IControllable_ReceiveInput(Rewired.Player)'
            0x06004B83 = 'System.Void Level::GenerateInternal(LevelConfig,System.Int32)'
            0x06004B74 = 'System.Void Level::OnLevelLoaded(System.Boolean)'
            0x06008077 = 'System.Boolean IslandSaveData::TryPopObjectsToScene()'
        }
        $create = $interop.LookupToken([int]0x0600807B)
        if ($create.FullName -cne 'Persistent IslandSaveData::TryCreateOrFind(IslandSaveData/ObjectData)' -or
            !$create.IsStatic -or $create.HasGenericParameters) { throw 'unexpected object restore method' }
        foreach ($token in $bindings.Keys) {
            $target = $interop.LookupToken([int]$token)
            if ($target.FullName -cne $bindings[$token] -or $target.IsStatic -or $target.HasGenericParameters) {
                throw "unexpected campaign binding $token"
            }
        }
        Write-Output "Private campaign interop: $($bindings.Count) matching instance methods"
    } finally { $interop.Dispose() }
    Write-Output "types=$actual; registration=$calls; guarded callbacks=9+4"
} finally { $asm.Dispose() }

[CmdletBinding()]
param([string]$GameDir = 'C:/Program Files (x86)/Steam/steamapps/common/Kingdom Two Crowns')
$ErrorActionPreference = 'Stop'
Add-Type -Path "$GameDir/BepInEx/core/Mono.Cecil.dll"
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$GameDir/BepInEx/interop/Assembly-CSharp.dll")
try {
    $module = $assembly.MainModule
    if ($module.Mvid.ToString() -cne 'd964f0cf-e7b4-4161-8518-7b10090e5858') { throw 'Unknown interop version.' }
    $signatures = @{
        0x0600A8D3 = 'System.Boolean World::get_IsWinter()'
        0x0600A95F = 'Coatsink.Common.ConstArray`1<Forest> World::get_boarViableForests()'
        0x0600B0FC = 'System.UInt32 Coatsink.Common.ConstArray`1::get_Length()'
        0x0600A955 = 'UnityEngine.GameObject World::get_boarSpawnGroupPrefab()'
        0x0600A959 = 'System.Boolean World::get_hasSpawnedBoarThisSeason()'
        0x0600A95B = 'BoarSpawnGroup World::get_boarSpawnGroup()'
        0x0600A906 = 'System.Void World::NotifyBoarBushSpawned(BoarSpawnGroup)'
        0x0600A8CF = 'System.Boolean WorldData::get_hasSpawnedBoarThisSeason()'
        0x060012A9 = 'System.Void BoarSpawnGroup::Init(Forest,UnityEngine.Vector3)'
        0x060012B1 = 'System.Boolean BoarSpawnGroup::IsPlayerValidToTrigger(Player)'
        0x060012B5 = 'System.Void BoarSpawnGroup::SpawnBoar()'
        0x060012C7 = 'System.Single BoarSpawnGroup::get_spawnBoarTime()'
        0x060012CD = 'Boar BoarSpawnGroup::get_spawnedBoar()'
        0x060012D9 = 'System.Boolean BoarSpawnGroup::get__spawnedBoar()'
        0x060012A1 = 'System.Boolean BoarSpawnData::get_hasSpawned()'
        0x0600122B = 'System.Int32 Boar::get_killReward()'
        0x0600122D = 'System.Single Boar::get_killRewardDelayPerCoin()'
        0x0600122F = 'CurrencyType Boar::get_rewardCurrencyType()'
        0x060011B1 = 'Il2CppSystem.Collections.Generic.IEnumerator`1<Coatsink.Common.Routine/Yield> Boar::SpawnRewardCurrency()'
        0x060011B2 = 'Il2CppSystem.Collections.Generic.IEnumerator`1<Coatsink.Common.Routine/Yield> Boar::SpawnLeftoverCurrency()'
        0x06008D53 = 'SteedType Steed::get_steedType()'
    }
    foreach ($id in $signatures.Keys) {
        $method = $module.LookupToken([int]$id)
        if ($method.IsStatic -or $method.FullName -cne $signatures[$id]) { throw "Unexpected binding for $($signatures[$id])" }
    }
    foreach ($pair in @(@('SteedType','Bear',0), @('SteedType','Gullinbursti',21), @('CurrencyType','Coins',0))) {
        $type = $module.GetType($pair[0])
        $field = $type.Fields | Where-Object { $_.Name -ceq $pair[1] }
        if (!$type.IsEnum -or !$field.IsLiteral -or $field.Constant -ne $pair[2]) { throw "Invalid enum $($pair[1])" }
    }
    Write-Output "PASS $($signatures.Count) winter interop bindings, steed and currency enums"
} finally { $assembly.Dispose() }

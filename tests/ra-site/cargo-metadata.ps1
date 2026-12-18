[CmdletBinding()]
param([string]$GameDir = 'C:/Program Files (x86)/Steam/steamapps/common/Kingdom Two Crowns')
$ErrorActionPreference = 'Stop'
# Read the IL2CPP wrappers as metadata. Do not load the game into this process.
Add-Type -Path "$GameDir/BepInEx/core/Mono.Cecil.dll"
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$GameDir/BepInEx/interop/Assembly-CSharp.dll")
try {
    $module = $assembly.MainModule
    if ($module.Mvid.ToString() -cne 'd964f0cf-e7b4-4161-8518-7b10090e5858') { throw 'Unknown interop version.' }
    $signatures = @{
        0x060067A0 = 'System.Int32 PlayerIslandData::get_playerId()'
        0x060067A6 = 'System.Int32 PlayerIslandData::get_carryingCargoDataID()'
        0x060067A8 = 'System.Int32 PlayerIslandData::get_carryingCargoVariant()'
        0x06006851 = 'Il2CppSystem.Object Player::Persistent_IBehaviour_RetrieveData()'
        0x06006852 = 'System.Void Player::Persistent_IBehaviour_ApplyData(Il2CppSystem.Object)'
        0x06006928 = 'System.Int32 Player::get_playerId()'
        0x060067F1 = 'PlayerCargoCarrier Player::get_CargoCarrier()'
        0x0600695A = 'CargoType PlayerCargoCarrier::get_CarryingCargoType()'
        0x0600695B = 'System.Int32 PlayerCargoCarrier::get_CarryingCargoID()'
        0x0600695C = 'System.Int32 PlayerCargoCarrier::get_CarryingCargoVariant()'
        0x0600695D = 'Data.PlayerCargoData PlayerCargoCarrier::get_CargoData()'
        0x0600695E = 'System.Boolean PlayerCargoCarrier::get_IsCarryingCargo()'
        0x06006953 = 'Data.PlayerCargoData PlayerCargo::get__cargoData()'
        0x06006948 = 'System.Void PlayerCargo::OnPayHandler(Player)'
        0x0600B072 = 'System.Int32 Data.PlayerCargoData::get_ID()'
        0x0600B074 = 'CargoType Data.PlayerCargoData::get__cargoType()'
        0x0600B07A = 'PlayerCargo Data.PlayerCargoData::get__cargoPrefab()'
        0x0600B07C = 'System.Boolean Data.PlayerCargoData::get__usesVariants()'
        0x0600B080 = 'Data.PlayerCargoData Data.PlayerCargoDataStorage::GetPlayerCargoData(System.Int32)'
        0x060075EE = 'System.Boolean PlayerCargoCollectionProject::get_IsPlaced()'
        0x060075F5 = 'Il2CppSystem.Collections.Generic.List`1<PlayerCargoCollector> PlayerCargoCollectionProject::get__collectors()'
        0x0600760C = 'System.Int32 PlayerCargoCollectorSaveData::get_PlayerCargoCollectorState()'
        0x06007613 = 'System.Boolean PlayerCargoCollector::get_IsPlaced()'
        0x06007614 = 'System.Boolean PlayerCargoCollector::get_UsesPayment()'
        0x0600761E = 'System.Void PlayerCargoCollector::OnTriggerEnter2D(UnityEngine.Collider2D)'
        0x06007623 = 'System.Void PlayerCargoCollector::OnPayHandler(Player)'
        0x06007624 = 'Il2CppSystem.Object PlayerCargoCollector::RetrieveData()'
        0x06007625 = 'System.Void PlayerCargoCollector::ApplyData(Il2CppSystem.Object)'
        0x0600763A = 'Data.PlayerCargoData PlayerCargoCollector::get__expectedCargo()'
        0x06010161 = 'System.Int32 PlayerCargoCollector/State::get_Uncollected()'
        0x06010163 = 'System.Int32 PlayerCargoCollector/State::get_Collected()'
        0x060065DF = 'System.Int32 PersistentId::get_Id()'
        0x060065E7 = 'Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray`1<System.Byte> PersistentMultiRouterSaveData::get_Data()'
        0x060065EB = 'Il2CppSystem.Object PersistentMultiRouter::RetrieveData()'
        0x060065EC = 'System.Void PersistentMultiRouter::ApplyData(Il2CppSystem.Object)'
        0x060065F1 = 'Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray`1<PersistentId> PersistentMultiRouter::get__persistentObjects()'
    }
    foreach ($token in $signatures.Keys) {
        $method = $module.LookupToken([int]$token)
        $static = $token -in 0x0600B080,0x06010161,0x06010163
        if ($method.FullName -cne $signatures[$token] -or $method.IsStatic -ne $static -or $method.HasGenericParameters) {
            throw "Unexpected cargo binding at token $token."
        }
    }
    $fields = @($module.GetType('Data.PlayerCargoData').Fields |
        Where-Object Name -CLike 'NativeFieldInfoPtr_*' |
        ForEach-Object { $_.Name.Substring('NativeFieldInfoPtr_'.Length) })
    if (($fields -join ',') -cne 'ID,_cargoType,_carriedSprite,_carriedMaterial,_cargoPrefab,_usesVariants') {
        throw 'Unexpected cargo definition layout.'
    }
    $enum = $module.GetType('CargoType')
    foreach ($pair in @(@('MirrorOfRa',6), @('StatueOfRa',7))) {
        $field = $enum.Fields | Where-Object { $_.Name -ceq $pair[0] }
        if (!$enum.IsEnum -or !$field.IsLiteral -or $field.Constant -ne $pair[1]) { throw 'Unexpected FreeRa cargo type.' }
    }
    Write-Output "PASS $($signatures.Count) cargo interop bindings, definition layout and FreeRa enum values"
} finally { $assembly.Dispose() }

# Check the serialized definitions and their reciprocal links to drop prefabs.
# The data ID, cargo enum and PersistentId are three different namespaces.
@'
const assert = require('node:assert/strict');
const a = require(process.argv[2])(process.argv[3]);
const offset = o => (a.int(o, 28) + 35) & ~3;
for (const [name, id, type] of [['MirrorOfRa', 12, 6], ['StatueOfRa', 11, 7]]) {
    const matches = [...a.objects.values()].filter(o => o.type === 114 && o.size >= 32 &&
        a.int(o, 28) === name.length + 4 && a.str(o, 28) === name + 'Data');
    assert.equal(matches.length, 1);
    const data = matches[0], p = offset(data);
    assert.equal(a.script(data), 'PlayerCargoData');
    assert.equal(data.size - p, 48);
    assert.equal(a.int(data, p), id);
    assert.equal(a.int(data, p + 4), type);
    assert.equal(a.int(data, p + 44), 0);
    const drop = a.objects.get(a.ref(data, p + 32));
    assert.equal(a.script(drop), 'PlayerCargo');
    assert.equal(a.name(a.objects.get(a.ref(drop, 0))), name + 'Object');
    assert.equal(a.ref(drop, offset(drop)), data.id);
}
console.log('PASS FreeRa cargo data IDs, types, variants and drop references');
'@ | & node.exe - "$PSScriptRoot/assets.cjs" "$GameDir/KingdomTwoCrowns_Data"
if ($LASTEXITCODE) { throw 'Unexpected FreeRa cargo assets.' }

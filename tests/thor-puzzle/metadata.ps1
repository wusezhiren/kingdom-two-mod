[CmdletBinding()]
param([string]$GameDir = 'C:/Program Files (x86)/Steam/steamapps/common/Kingdom Two Crowns')
$ErrorActionPreference = 'Stop'
# Static metadata only. Never initialize Unity or call a game method.
Add-Type -Path "$GameDir/BepInEx/core/Mono.Cecil.dll"
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$GameDir/BepInEx/interop/Assembly-CSharp.dll")
try {
    $module = $assembly.MainModule
    if ($module.Mvid.ToString() -cne 'd964f0cf-e7b4-4161-8518-7b10090e5858') { throw 'Unknown interop version.' }
    $signatures = @{
        0x06007101 = 'Il2CppSystem.Collections.Generic.List`1<ThorPuzzlePillarData> ThorPuzzleSaveData::get_pillarsData()'
        0x06007103 = 'System.Int32 ThorPuzzleSaveData::get_state()'
        0x06007109 = 'Il2CppSystem.Object ThorPuzzleController::RetrieveData()'
        0x0600712C = 'System.Int32 ThorPuzzlePillarData::get_CurrentSignIndex()'
        0x06007133 = 'PuzzleController ThorPuzzlePillar::get_puzzleController()'
        0x0600713D = 'System.Int32 ThorPuzzlePillar::GetStateIndex()'
        0x06007154 = 'Il2CppSystem.Collections.Generic.List`1<ThorPuzzlePillar/PillarState> ThorPuzzlePillar::get_pillarStates()'
        0x060070FA = 'System.Int32 PuzzleController::get__State_k__BackingField()'
        0x06007116 = 'System.Void ThorPuzzleHammer::Pay()'
        0x06007117 = 'System.Boolean ThorPuzzleHammer::CanPay(Player)'
        0x06007118 = 'System.Void ThorPuzzleHammer::OnHammerPickedUp()'
        0x0600603C = 'Player Payable::get_interactingPlayer()'
        0x06006801 = 'ItemOfPower/ItemType Player::get_equippedItemOfPower()'
        0x06006825 = 'System.Void Player::UpdateActionState(System.Int32,System.Boolean,System.Boolean,System.Boolean,System.Boolean)'
        0x0600682F = 'System.Void Player::UpdatePayState(System.Boolean,System.Boolean,System.Boolean)'
        0x0600682C = 'System.Void Player::SelectPayable(Payable)'
        0x06007137 = 'System.Void ThorPuzzlePillar::Pay()'
        0x0600713B = 'System.Boolean ThorPuzzlePillar::IsInCorrectState()'
        0x0600603A = 'System.Int32 Payable::GetPlayerPrice(Player)'
        0x06006070 = 'System.Single Payable::PlayerPayPoint()'
        0x0600A392 = 'System.Int32 Wallet::GetCurrency(CurrencyType)'
    }
    foreach ($id in $signatures.Keys) {
        $method = $module.LookupToken([int]$id)
        if ($method.IsStatic -or $method.FullName -cne $signatures[$id]) { throw 'Unexpected Thor binding.' }
    }
    $state = $module.GetType('ThorPuzzleController/ThorPuzzleState')
    $values = @($state.Fields | Where-Object IsLiteral | ForEach-Object { "$($_.Name)=$($_.Constant)" })
    if (!$state.IsEnum -or ($values -join ',') -cne 'NotSolved=0,Solved=1,HammerTaken=2') {
        throw 'Unexpected puzzle states.'
    }
    foreach ($pair in @(@('ItemOfPower/ItemType', 'ThorItem', 1), @('Player/LockState', 'Unlocked', 2))) {
        $enum = $module.GetType($pair[0])
        $field = $enum.Fields | Where-Object { $_.Name -ceq $pair[1] }
        if (!$enum.IsEnum -or !$field.IsLiteral -or $field.Constant -ne $pair[2]) { throw 'Unexpected equipment enum.' }
    }
    Write-Output "PASS $($signatures.Count) Thor interop bindings, puzzle, equipment and unlock enums"
} finally { $assembly.Dispose() }

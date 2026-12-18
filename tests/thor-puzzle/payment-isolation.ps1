[CmdletBinding()]
param(
    [string]$GameDir = 'C:/Program Files (x86)/Steam/steamapps/common/Kingdom Two Crowns',
    [string]$Dotnet = 'dotnet'
)
$ErrorActionPreference = 'Stop'
Add-Type -Path "$GameDir/BepInEx/core/Mono.Cecil.dll"
foreach ($flavor in 'default', 'reward', 'payment') {
    $reward = $flavor -ne 'default'
    $payment = $flavor -eq 'payment'
    $options = @("-p:GameDir=$GameDir", "-p:Reward=$reward", "-p:Payment=$payment",
        "-p:BaseIntermediateOutputPath=obj/$flavor/", "-p:BaseOutputPath=bin/$flavor/")
    & $Dotnet build "$PSScriptRoot/ThorPuzzle.csproj" -c Release -warnaserror @options
    if ($LASTEXITCODE -ne 0) { throw "Failed to compile $flavor" }
    $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$PSScriptRoot/bin/$flavor/Release/net6.0/ThorPuzzle.dll")
    try {
        $owner = $assembly.MainModule.GetType('KingdomThreeIslands.Core.ProfileDrill')
        $active = $assembly.MainModule.GetType('KingdomThreeIslands.Core.ProfileDrill/ActiveStart')
        $methods = @($owner.Methods) + @($active.Methods)
        foreach ($method in 'InstallThorPaymentTest', 'TestPay', 'TestWalk', 'TestTurn', 'TickThorPaymentTest') {
            if (($methods.Name -ccontains $method) -ne $payment) { throw "Unexpected $method in $flavor" }
        }
        if (($methods.Name -ccontains 'InstallThorReward') -ne $reward) { throw "Unexpected reward hooks in $flavor" }
        $calls = @($methods | Where-Object HasBody | ForEach-Object { $_.Body.Instructions } |
            Where-Object { $_.OpCode.Name -in 'call', 'callvirt' } | ForEach-Object { $_.Operand.FullName })
        if ($payment) {
            foreach ($required in 'Player::SelectPayable', 'Payable::CanPay', 'Payable::CanSelect',
                'ThorPuzzlePillar::GetStateIndex', 'ThorPuzzlePillar::IsInCorrectState', 'Wallet::GetCurrency') {
                if (!($calls -match [regex]::Escape($required))) { throw "Missing $required" }
            }
        }
        if ($calls -match '::(Pay|FakePay|PerformPay|TransactionComplete|DebugPayForSelection|ChangeState|SwapRune|CheckIfSolved|OnSolved|OnHammerPickedUp|SetPayState|SetRulerItemLockState|set_equippedItemOfPower|set_position|set__payState|set_interactingPlayer)\(' -or
            $calls -match 'Wallet::(SetCurrency|FastSetCurrency|AddCurrency|RemoveCurrency|set_\w+)\(') {
            throw 'Unexpected direct gameplay mutation'
        }
        Write-Output "PASS $flavor hook isolation and native call checks"
    }
    finally { $assembly.Dispose() }
}

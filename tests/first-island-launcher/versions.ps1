[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
# Parse only the launcher's selector and read-only validation helpers. Never
# source the full script or call any installation, process or save routine.
$launcher = (Resolve-Path -LiteralPath "$PSScriptRoot\..\..\tools\Start-FirstIsland.ps1").Path
$source = [IO.File]::ReadAllBytes($launcher)
if ([BitConverter]::ToString($source, 0, 3) -cne 'EF-BB-BF') { throw 'Expected UTF-8 BOM.' }
$tokens = $null
$errors = $null
$tree = [Management.Automation.Language.Parser]::ParseFile($launcher,[ref]$tokens,[ref]$errors)
if ($errors.Count) { throw 'Launcher parse failed.' }
foreach ($name in 'Assert-OrdinaryPath', 'Assert-Hash', 'Read-ManualTrial') {
    $definition = @($tree.EndBlock.Statements | Where-Object {
        $_ -is [Management.Automation.Language.FunctionDefinitionAst] -and $_.Name -ceq $name
    })
    if ($definition.Count -ne 1) { throw 'Expected exactly one launcher helper.' }
    . ([scriptblock]::Create($definition[0].Extent.Text))
}
$text = $tree.Extent.Text
$pinned = '7B8DA7AD990E8F2634517D76BC407414588AD771D2D0A979066FC3ADDFCE6790'
$secondPin = '101F76032482E107B44F66885E24A1444464DD83DA3629870B520E0AB0BE9CE5'
$currentPin = [regex]::Match($text, '(?m)^\$trialHash = ''([A-F0-9]{64})''\r?$').Groups[1].Value
if (!$currentPin -or $currentPin -ceq $pinned -or
    !$text.Contains('$candidate = "$PSScriptRoot\first-island-trial.bin"')) { throw 'Current trial pin missing.' }
# Before promotion the second build is the default. Once a third build is
# selected for new games, the second must remain available by its exact pin.
$hasPrevious = $text.Contains('$previousTrialHash')
if ($currentPin -cne $secondPin -or $hasPrevious) {
    if (!$text.Contains(('$previousTrialHash = ''{0}''' -f $secondPin)) -or
        !$text.Contains('$previousCandidate = "$PSScriptRoot\first-island-trial-101F7603.bin"')) {
        throw 'The 101F7603 trial must remain pinned after an upgrade.'
    }
}
if (!$text.Contains(('$legacyTrialHash = ''{0}''' -f $pinned)) -or
    !$text.Contains('$legacyCandidate = "$PSScriptRoot\first-island-trial-7B8DA7AD.bin"') -or
    !$text.Contains('Write-NewText $next "$id $seq $hash $trialHash"') -or
    !$text.Contains('$ContinueTrial -and $expectedReceipt -cne $digest')) { throw 'Launcher pin or receipt binding missing.' }
$order = @('$lease = [IO.File]::Open(', '$manual = Read-ManualTrial', '$trialHash = $manual.Build',
    '$candidate = $manual.Binary', 'Assert-Hash $candidate $trialHash', '$digest = & node.exe $verifyReceipt --preflight',
    'Assert-Hash $receipt.FullName $digest', 'Write-NewText "$round\build.txt" $trialHash',
    'Set-PluginCopy $candidate $original $trialHash', 'Test-Archive $before $globalFile',
    'Confirm-AfterExit $before $request', 'Write-NewText $next "$id $seq $hash $trialHash"')
$at = -1
foreach ($event in $order) {
    $at = $text.IndexOf($event, $at + 1, [StringComparison]::Ordinal)
    if ($at -lt 0) { throw 'Launcher verification order changed.' }
}
$ResumeRound = $DevelopmentBuild = ''
$SmokeTest = $false
$ResumeSequence = 0
$homeDir = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) ('kti-launcher-' + [guid]::NewGuid().ToString('N'))))
$id = [guid]::NewGuid().ToString('N')
$receiptHash = 'B' * 64
$pointer = Join-Path $homeDir 'five-last.txt'
$round = Join-Path $homeDir "round-$id"
$record = Join-Path $round 'build.txt'
$candidate = Join-Path $homeDir 'first-island-trial.bin'
$legacyCandidate = Join-Path $homeDir 'first-island-trial-7B8DA7AD.bin'
$previousCandidate = Join-Path $homeDir 'first-island-trial-101F7603.bin'
$previousTrialHash = ''
$script:count = 0
function Test-Resolution([string]$Expected) {
    $result = Read-ManualTrial
    Assert-Hash $result.Binary $result.Build
    if ($result.Binary -cne $Expected -or $result.Round -cne $id -or $result.Sequence -ne 17 -or
        $result.Receipt -cne $receiptHash) { throw 'Unexpected selection.' }
    $script:count++
}
function Test-Refused {
    try {
        $result = Read-ManualTrial
        Assert-Hash $result.Binary $result.Build
    } catch {
        $script:count++
        return
    }
    throw "Invalid trial request accepted after $script:count checks."
}
if (Test-Path -LiteralPath $homeDir) { throw 'Test folder already present.' }
[void][IO.Directory]::CreateDirectory($homeDir)
try {
    [void][IO.Directory]::CreateDirectory($round)
    [IO.File]::WriteAllText($candidate, 'old-fixture')
    $legacyTrialHash = $trialHash = (Get-FileHash -LiteralPath $candidate).Hash
    [IO.File]::WriteAllText($record, $legacyTrialHash)
    $legacyLine = "$id 17 $receiptHash"
    Test-Refused
    [IO.File]::WriteAllText($pointer, $legacyLine)
    Test-Resolution $candidate
    [IO.File]::WriteAllText($candidate, 'new-fixture')
    $trialHash = (Get-FileHash -LiteralPath $candidate).Hash
    Test-Refused
    [IO.File]::WriteAllText($legacyCandidate, 'wrong-fixture')
    Test-Refused
    [IO.File]::WriteAllText($legacyCandidate, 'old-fixture')
    Test-Resolution $legacyCandidate
    [IO.File]::WriteAllText($pointer, "$legacyLine $legacyTrialHash")
    Test-Resolution $legacyCandidate
    [IO.File]::WriteAllText($pointer, "$legacyLine $trialHash")
    Test-Refused
    [IO.File]::WriteAllText($record, $trialHash)
    Test-Resolution $candidate
    [IO.File]::WriteAllText($pointer, $legacyLine)
    Test-Refused
    [IO.File]::WriteAllText($record, $legacyTrialHash)
    $unknown = 'A' * 64
    foreach ($bad in @("$legacyLine $unknown", "$legacyLine $($legacyTrialHash.ToLowerInvariant())",
        "$legacyLine extra", "$legacyLine ", ($legacyLine + [Environment]::NewLine),
        "$id 0 $receiptHash", "$id 01 $receiptHash", "$id 100000000 $receiptHash",
        "$id 17 abc", "$('0' * 32) 17 $receiptHash", "../round 17 $receiptHash")) {
        [IO.File]::WriteAllText($pointer, $bad)
        Test-Refused
    }
    [IO.File]::WriteAllText($pointer, "$legacyLine $unknown")
    [IO.File]::WriteAllText($record, $unknown)
    Test-Refused
    [IO.File]::WriteAllText($pointer, $legacyLine)
    [IO.File]::WriteAllText($record, $legacyTrialHash)
    $SmokeTest = $true
    Test-Refused
    $SmokeTest = $false
    $DevelopmentBuild = $legacyTrialHash
    Test-Refused
    $DevelopmentBuild = ''
    $ResumeRound = $id
    Test-Refused
    $ResumeRound = ''
    $ResumeSequence = 17
    Test-Refused
    $ResumeSequence = 0
    Test-Resolution $legacyCandidate
    if ([IO.File]::ReadAllText($pointer) -cne $legacyLine -or [IO.File]::ReadAllText($record) -cne $legacyTrialHash) {
        throw 'Selector modified a source record.'
    }
    # Roll the default binary forward without changing the previous round.
    $previousTrialHash = $trialHash
    [IO.File]::WriteAllText($record, $previousTrialHash)
    [IO.File]::WriteAllText($pointer, "$legacyLine $previousTrialHash")
    Test-Resolution $candidate
    [IO.File]::WriteAllText($candidate, 'third-fixture')
    $trialHash = (Get-FileHash -LiteralPath $candidate).Hash
    Test-Refused
    [IO.File]::WriteAllText($previousCandidate, 'third-fixture')
    Test-Refused
    [IO.File]::WriteAllText($previousCandidate, 'new-fixture')
    if ($hasPrevious) { Test-Resolution $previousCandidate } else { Test-Refused }
    # Check every pointer/round pair, including the old implicit first pin.
    $builds = @{$trialHash = $candidate; $legacyTrialHash = $legacyCandidate}
    if ($hasPrevious) { $builds[$previousTrialHash] = $previousCandidate }
    foreach ($origin in $builds.Keys) {
        [IO.File]::WriteAllText($record, $origin)
        foreach ($pin in $builds.Keys) {
            [IO.File]::WriteAllText($pointer, "$legacyLine $pin")
            if ($origin -ceq $pin) { Test-Resolution $builds[$origin] } else { Test-Refused }
        }
        [IO.File]::WriteAllText($pointer, $legacyLine)
        if ($origin -ceq $legacyTrialHash) { Test-Resolution $legacyCandidate } else { Test-Refused }
    }
    Write-Output "PASS $script:count offline trial version checks, launcher order and UTF-8 BOM"
} finally {
    # Only remove the individual files created for this run. Refuse nonempty directories.
    foreach ($file in @($record, $pointer, $candidate, $legacyCandidate, $previousCandidate)) {
        if ([IO.File]::Exists($file)) { [IO.File]::Delete($file) }
    }
    if ([IO.Directory]::Exists($round)) { [IO.Directory]::Delete($round, $false) }
    [IO.Directory]::Delete($homeDir, $false)
}

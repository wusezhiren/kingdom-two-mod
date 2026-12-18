param()
$ErrorActionPreference = 'Stop'
$launcher = Join-Path $PSScriptRoot '..\..\tools\Start-FirstIsland.ps1'
$audit = Join-Path $PSScriptRoot '..\global-audit\audit.mjs'
$tokens = $errors = $null
$tree = [Management.Automation.Language.Parser]::ParseFile($launcher,[ref]$tokens,[ref]$errors)
if ($errors.Count) { throw 'Invalid launcher.' }
foreach ($name in 'Assert-OrdinaryPath','Assert-Hash','Test-Archive','Confirm-AfterExit') {
    $def = @($tree.EndBlock.Statements | Where-Object {
        $_ -is [Management.Automation.Language.FunctionDefinitionAst] -and $_.Name -ceq $name
    })
    if ($def.Count -ne 1) { throw 'Expected one helper.' }
    . ([scriptblock]::Create($def[0].Extent.Text))
}
# No game, Steam, real user data, installation or launcher entry point.
$live = Join-Path ([IO.Path]::GetTempPath()) ('kti-exit-' + [guid]::NewGuid().ToString('N'))
$journal = Join-Path $live 'journal'
$globalFile = Join-Path $live 'global-v35'
$snapshot = Join-Path $live 'snapshot'
$handles = [Collections.Generic.List[object]]::new()
function Assert-Idle { if ($case -eq 'busy') { throw 'Simulated concurrent game.' } }
function Write-SyntheticArchive([string]$path, [string]$mode) {
    $rows = @(0..9 | ForEach-Object {
        @{realStartDateTime=$_;biomeIndex=0;challengeId=0;playTimeDays=0;currentLand=0;_islands=@()}
    })
    $obj = @{_currentCampaign=0;_currentChallenge=0;campaigns=$rows}
    if ($mode -eq 'later') { $rows[9].playTimeDays = 1 }
    if ($mode -eq 'first') { $rows[0].playTimeDays = 1 }
    if ($mode -eq 'shared') { $obj['shared'] = 1 }
    if ($mode -eq 'short') { $obj.campaigns = $rows[0..8] }
    $bytes = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json $obj -Depth 8 -Compress))
    $stream = [IO.File]::Create($path)
    try {
        $zip = [IO.Compression.GZipStream]::new($stream,[IO.Compression.CompressionMode]::Compress)
        try { $zip.Write($bytes,0,$bytes.Length) } finally { $zip.Dispose() }
    } finally { $stream.Dispose() }
}
function Start-Sleep([int]$Seconds) {
    if ($Seconds -lt 15 -or $handles.Count -ne 0) { throw 'Files still locked during sync.' }
    $script:waited = $true
    if ($case -eq 'journal') { [IO.File]::WriteAllText($journal, 'changed') }
    if ($case -eq 'snapshot') { Write-SyntheticArchive $snapshot 'later' }
    Write-SyntheticArchive $globalFile $case
}
[void][IO.Directory]::CreateDirectory($live)
try {
    foreach ($case in 'same','later','first','shared','short','journal','snapshot','busy') {
        Write-SyntheticArchive $snapshot 'same'
        Write-SyntheticArchive $globalFile 'same'
        $request = ('1' * 32) + ' ' + (Get-FileHash -LiteralPath $snapshot).Hash
        [IO.File]::WriteAllText($journal, $request)
        $handles.Add([IO.File]::Open($globalFile,'Open','Read','Read'))
        $script:waited = $false
        $ok = $false
        try { Confirm-AfterExit $snapshot $request; $ok = $true }
        catch { if ($case -eq 'same') { throw } }
        finally {
            foreach ($handle in $handles) { $handle.Dispose() }
            $handles.Clear()
        }
        if (!$script:waited -or $ok -ne ($case -eq 'same') -or [IO.File]::Exists($journal) -eq $ok) {
            throw "Unexpected exit verification result for $case"
        }
    }
    Write-Output 'PASS 8 post-unlock checks including later slot, metadata, journal, backup and reentry'
} finally {
    foreach ($path in $snapshot,$globalFile,$journal) { [IO.File]::Delete($path) }
    [IO.Directory]::Delete($live,$false)
}

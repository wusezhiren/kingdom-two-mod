[CmdletBinding()]
param([switch]$CheckOnly, [switch]$RaSite, [switch]$Hammer,
    [ValidatePattern('^[a-f0-9]{32}$')][string]$FirstRound)
$ErrorActionPreference = 'Stop'
$launcher = "$PSScriptRoot\..\..\tools\Start-FirstIsland.ps1"
$verifier = "$PSScriptRoot\..\first-slot-recovery\creation.mjs"
$candidate = "$PSScriptRoot\..\..\bin\ProfileDrill\Release\net6.0\KingdomThreeIslands.dll"
$live = "$HOME\AppData\LocalLow\noio\KingdomTwoCrowns\Release\global-v35"
$hash = (Get-FileHash -LiteralPath $candidate).Hash
$sequence = 1
function Invoke-ArtifactRound([string]$Source) {
    $options = @{ SmokeTest = $true; DevelopmentBuild = $hash }
    if (!$Source) {
        $options.VerifyMiriam = $true
        $options.VerifyHammer = $Hammer
    }
    if ($Source) {
        $options.ResumeRound = $Source
        $options.ResumeSequence = $sequence
    }
    $result = @(& $launcher @options | Where-Object { $_.TrialRound })
    if ($result.Count -ne 1 -or $result[0].TrialBuild -cne $hash -or
        $result[0].TrialRound -cnotmatch '^[0-9a-f]{32}$') { throw '未取得已结束且核对成功的轮次。' }
    return $result[0].TrialRound
}
& $launcher -CheckOnly -SmokeTest -DevelopmentBuild $hash
if ($CheckOnly) { return }
$first = if ($FirstRound) { $FirstRound } else { Invoke-ArtifactRound }
$preflight = if ($Hammer) { '--thor-preflight' } else { '--first-artifact-preflight' }
$sequence = & node.exe $verifier $preflight $first $hash $live
if ($LASTEXITCODE -or $sequence -cnotmatch '^[1-9][0-9]{0,7}$') { throw '首轮神器及检查点未通过核验。' }
$second = Invoke-ArtifactRound $first
$mode = if ($Hammer) { '--thor-pair' } elseif ($RaSite) { '--ra-pair' } else { '--playable-pair' }
$extra = @()
if ($Hammer) { $extra += $sequence }
& node.exe $verifier $mode $first $second $hash $live @extra
if ($LASTEXITCODE) { throw '重启和再保存记录未通过核验。' }

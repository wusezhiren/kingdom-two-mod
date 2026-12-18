[CmdletBinding()]
param([switch]$CheckOnly, [switch]$SmokeTest, [switch]$ContinueTrial,
    [switch]$VerifyMiriam, [switch]$VerifyPillar, [switch]$VerifyClaim, [switch]$VerifyHammer, [switch]$VerifyHud,
    [ValidatePattern('^[A-F0-9]{64}$')][string]$DevelopmentBuild,
    [switch]$ReplayThorFixture,
    [ValidatePattern('^[a-f0-9]{32}$')][string]$ResumeRound,
    [ValidateRange(1,99999999)][int]$ResumeSequence,
    [ValidateRange(1,5)][int]$Saves = 1)
$ErrorActionPreference = 'Stop'
if ($VerifyHud -and !$SmokeTest) { throw '信息层检查只用于自动隔离测试。' }
if ($ReplayThorFixture -and (!$SmokeTest -or !$DevelopmentBuild -or $ContinueTrial -or
    $ResumeRound -cne '0bd6a0ab3cba485dac7e2eacffe396f5' -or $ResumeSequence -ne 2)) {
    throw '仅允许开发版回放已核验的雷神锤隔离样本。'
}
if ($VerifyHammer) { $VerifyClaim = $true }
if ($VerifyClaim) { $VerifyPillar = $true }
if ($VerifyPillar) { $VerifyMiriam = $true }
if ($VerifyMiriam -and (!$SmokeTest -or !$DevelopmentBuild -or $ResumeRound -or $ContinueTrial)) {
    throw '连续施法验证只支持开发版自动新开。'
}
$steam = 'C:\Program Files (x86)\Steam'
$game = "$steam\steamapps\common\Kingdom Two Crowns"
$be = "$game\BepInEx"
$plugins = "$be\plugins"
$dll = "$plugins\KingdomThreeIslands.dll"
$original = 'F5383CD8EF141604CF69E5889D4547DF7D4B75CE7043150228F1C5F3C41186D4'
$trialHash = '101F76032482E107B44F66885E24A1444464DD83DA3629870B520E0AB0BE9CE5'
$candidate = "$PSScriptRoot\first-island-trial.bin"
# 早期手动指针没有版本字段，只能对应首个通过验证的固定构建。
$legacyTrialHash = '7B8DA7AD990E8F2634517D76BC407414588AD771D2D0A979066FC3ADDFCE6790'
$legacyCandidate = "$PSScriptRoot\first-island-trial-7B8DA7AD.bin"
if ($DevelopmentBuild) {
    if (!$SmokeTest) { throw '开发版仅用于自动隔离测试。' }
    $candidate = "$PSScriptRoot\..\bin\ProfileDrill\Release\net6.0\KingdomThreeIslands.dll"
    $trialHash = $DevelopmentBuild
}
$audit = "$PSScriptRoot\..\tests\global-audit\audit.mjs"
$verifyReceipt = "$PSScriptRoot\..\tests\first-slot-recovery\creation.mjs"
$live = "$HOME\AppData\LocalLow\noio\KingdomTwoCrowns\Release"
$homeDir = "$env:LOCALAPPDATA\Temp\opencode\ktc-menu-trial-1217"
$control = "$homeDir\profile-drill.txt"
$journal = "$homeDir\manual-restore.txt"
$log = "$be\LogOutput.log"
$handles = [Collections.Generic.List[object]]::new()

function Assert-OrdinaryPath([string]$Path) {
    $item = Get-Item -LiteralPath $Path -Force
    while ($item) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw '拒绝链接目录或文件。' }
        if ($item.PSIsContainer) { $item = $item.Parent } else { $item = $item.Directory }
    }
}
function Assert-Hash([string]$Path, [string]$Expected) {
    Assert-OrdinaryPath $Path
    if ((Get-FileHash -LiteralPath $Path).Hash -cne $Expected) { throw "文件版本不匹配，已停止。$([IO.Path]::GetFileName($Path))" }
}
function Read-ManualTrial {
    if ($ResumeRound -or $ResumeSequence -or $SmokeTest -or $DevelopmentBuild) { throw '续玩参数冲突。' }
    $pointer = Join-Path $homeDir 'five-last.txt'
    if (!(Test-Path -LiteralPath $pointer)) { throw '还没有通过校验的五岛试玩进度，请先新开试玩并等待自然保存。' }
    Assert-OrdinaryPath $pointer
    $line = [IO.File]::ReadAllText($pointer)
    if ($line -cnotmatch '\A([a-f0-9]{32}) ([1-9][0-9]{0,7}) ([A-F0-9]{64})(?: ([A-F0-9]{64}))?\z') {
        throw '上次试玩记录不完整。'
    }
    $sourceRound = $Matches[1]
    $sequence = [int]$Matches[2]
    $receiptHash = $Matches[3]
    $build = if ($Matches[4]) { $Matches[4] } else { $legacyTrialHash }
    if ($sourceRound -ceq ('0' * 32)) { throw '上次试玩轮次无效。' }
    # 归档只指定版本标识。插件路径固定在本地工具目录。
    $binary = if ($build -ceq $trialHash) { $candidate }
        elseif ($build -ceq $legacyTrialHash) { $legacyCandidate }
        else { throw '续玩所需版本未经过验证。' }
    $record = Join-Path $homeDir "round-$sourceRound\build.txt"
    Assert-OrdinaryPath $record
    if ([IO.File]::ReadAllText($record) -cne $build) { throw '续玩指针与原试玩版本不一致。' }
    [pscustomobject]@{
        Round = $sourceRound
        Sequence = $sequence
        Receipt = $receiptHash
        Build = $build
        Binary = $binary
    }
}
function Assert-Idle {
    if (Get-Process -Name KingdomTwoCrowns -ErrorAction SilentlyContinue) { throw '请先正常退出游戏。' }
}
function Write-NewText([string]$Path, [string]$Value) {
    $stream = [IO.File]::Open($Path,'CreateNew','Write','None')
    try {
        $bytes = [Text.Encoding]::ASCII.GetBytes($Value)
        $stream.Write($bytes,0,$bytes.Length)
        $stream.Flush($true)
    } finally { $stream.Dispose() }
}
function Set-PluginCopy([string]$Source, [string]$From, [string]$To) {
    Assert-Idle
    Assert-Hash $Source $To
    $stage = Join-Path $plugins ("kti-" + [guid]::NewGuid().ToString('N') + '.tmp')
    [IO.File]::Copy($Source, $stage)
    Assert-Hash $stage $To
    Assert-Hash $dll $From
    Assert-Idle
    [IO.File]::Replace($stage, $dll, "$stage.previous")
    Assert-Hash $dll $To
    Assert-Hash "$stage.previous" $From
    Remove-Item -LiteralPath "$stage.previous"
}
function Restore-Trial([string]$Request) {
    Assert-Idle
    if ($Request -cnotmatch '^[a-f0-9]{32} [A-F0-9]{64}$') { throw '无效的试玩恢复记录。' }
    $dir = Join-Path $homeDir ('round-' + $Request.Substring(0,32))
    Assert-Hash "$dir\original.bin" $original
    $installed = $trialHash
    if (Test-Path -LiteralPath "$dir\build.txt") {
        Assert-OrdinaryPath "$dir\build.txt"
        $installed = [IO.File]::ReadAllText("$dir\build.txt")
        if ($installed -cnotmatch '^[A-F0-9]{64}$') { throw '试玩版本记录不完整。' }
    }
    if ((Get-FileHash -LiteralPath $dll).Hash -ceq $installed) {
        Set-PluginCopy "$dir\original.bin" $installed $original
    }
    Assert-Hash $dll $original
    if (Test-Path -LiteralPath $control) {
        Assert-OrdinaryPath $control
        if ([IO.File]::ReadAllText($control) -cne $Request) { throw '另一测试正在运行，停止清理。' }
        Remove-Item -LiteralPath $control
    }
    Write-Host '已还原原插件。'
}
function Test-Archive([string]$First, [string]$Second) {
    $json = & node.exe $audit $First $Second
    if ($LASTEXITCODE -ne 0 -or !$json) { throw '存档逐槽检查失败。' }
    $diff = $json | ConvertFrom-Json
    if (($diff.campaignsLengths -join ',') -ne '10,10' -or $diff.changedIndices.Count -ne 0 -or $diff.outsideChanged -ne $false) {
        throw '检测到存档语义差异，已保留对照副本，未自动回写。'
    }
    & node.exe $audit --check-startup trial $Second | Out-Null
    if ($LASTEXITCODE -ne 0) { throw '退出后未能复核首槽选中与十项独立身份。' }
}
function Confirm-AfterExit([string]$Snapshot, [string]$Request) {
    # AutoCloud may retry after the game has released its files. Keep the
    # journal and launcher lease until a second, post-unlock audit succeeds.
    foreach ($handle in $handles) { $handle.Dispose() }
    $handles.Clear()
    Write-Host '正在等待 Steam 退出同步，随后复查正式存档。'
    Start-Sleep -Seconds 30
    Assert-Idle
    Assert-Hash $Snapshot $Request.Substring(33)
    Assert-OrdinaryPath "$live\global-v35"
    $handles.Add([IO.File]::Open("$live\global-v35",'Open','Read','Read'))
    Test-Archive $Snapshot "$live\global-v35"
    Assert-OrdinaryPath $journal
    if ([IO.File]::ReadAllText($journal) -cne $Request) { throw '恢复记录已变化，停止清理。' }
    Remove-Item -LiteralPath $journal
}
function Read-TrialLog {
    if (!(Test-Path -LiteralPath $log) -or (Get-Item -LiteralPath $log).LastWriteTimeUtc -lt $start) { return '' }
    $stream = [IO.File]::Open($log,'Open','Read','ReadWrite, Delete')
    try {
        if ($stream.Length -gt 16MB) { throw '启动日志超过限制。' }
        $reader = [IO.StreamReader]::new($stream)
        try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
    } finally { $stream.Dispose() }
}

Assert-Idle
if ([IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') -ine "$env:LOCALAPPDATA\Temp") { throw '当前临时目录尚未验证。' }
[void][IO.Directory]::CreateDirectory($homeDir)
Assert-OrdinaryPath $homeDir
$lease = [IO.File]::Open("$homeDir\manual.lock",'OpenOrCreate','ReadWrite','None')
try {
    if (Test-Path -LiteralPath $journal) {
        Assert-OrdinaryPath $journal
        if ($CheckOnly) { throw '检测到未结束的试玩，请重新运行试玩入口恢复。' }
        $pending = [IO.File]::ReadAllText($journal)
        if ($pending -cnotmatch '\A[a-f0-9]{32} [A-F0-9]{64}\z') { throw '无效的恢复记录。' }
        Restore-Trial $pending
        $prior = Join-Path $homeDir ('round-' + $pending.Substring(0,32))
        $snapshot = "$prior\before\saves\Release\global-v35"
        Confirm-AfterExit $snapshot $pending
        Write-Host '上次试玩异常中断。已恢复并核对正式存档，请再次双击启动新试玩。'
        return
    }
    if ((Test-Path -LiteralPath $control) -or (Test-Path -LiteralPath "$homeDir\world-transfer.txt")) { throw '存在其他隔离测试。' }
    if ($ContinueTrial) {
        $manual = Read-ManualTrial
        $ResumeRound = $manual.Round
        $ResumeSequence = $manual.Sequence
        $expectedReceipt = $manual.Receipt
        $trialHash = $manual.Build
        $candidate = $manual.Binary
    }
    Assert-Hash $candidate $trialHash
    Assert-Hash $dll $original
    Assert-Hash "$game\GameAssembly.dll" 'EA0DAF31FA630B063059F26A09DC4DB36AD4CE32076A5A4CD341A4C236937E21'
    Assert-Hash "$game\KingdomTwoCrowns.exe" '7A2F89436A7C9BE8DA99CE7A706074C25F6EF2D2B1D497624E64D54FF11CF2F5'
    Assert-Hash "$be\interop\Assembly-CSharp.dll" '2EA4CB6E5C7AFBB03CBE892E0CCF895AC77C8CD086C01CEDA85DC3EAC88D7164'
    Assert-Hash "$plugins\KingdomCampaignHud.dll" '55331A1DD83B5F4FF2BDC254EB7BE6624BD9FCFE7DCF5612CFF9396FC7935100'
    if (@(Get-ChildItem -LiteralPath $plugins -Filter '*.dll' -File -Recurse).Count -ne 2) { throw '检测到未验证的其他插件。' }
    $config = Get-Content -LiteralPath "$be\config\com.kingdom.threeislands.cfg" -Raw -Encoding UTF8
    foreach ($key in 'EnableMod','ShowFiveIslandLauncher','EnableFiveIslandLauncherHotkeys','EnableEntryPreview') {
        $wanted = if ($key -in 'EnableMod','ShowFiveIslandLauncher') { 'true' } else { 'false' }
        if ([regex]::Matches($config,"(?im)^\s*$key\s*=").Count -ne 1 -or $config -notmatch "(?im)^\s*$key\s*=\s*$wanted\s*$") {
            throw "配置不符合试玩条件。$key"
        }
    }
    $client = @(Get-Process -Name steam -ErrorAction SilentlyContinue)
    if ($client.Count -ne 1 -or $client[0].Path -ine "$steam\steam.exe" -or $client[0].SessionId -ne (Get-Process -Id $PID).SessionId) {
        throw '请先启动本机 Steam 客户端。'
    }
    Assert-OrdinaryPath $live
    $files = @(Get-ChildItem -LiteralPath $live -Force)
    if ($files.Count -ne 7) { throw '当前正式存档目录与已验证环境不一致。' }
    foreach ($file in $files) {
        Assert-OrdinaryPath $file.FullName
        if ($file.PSIsContainer -or $file.Name -match '^island-|temp$') { throw '存在独立岛档或未完成的保存。' }
        if ($file.Name -ne 'steam_autocloud.vdf') { $handles.Add([IO.File]::Open($file.FullName,'Open','Read','Read')) }
    }
    $globalFile = "$live\global-v35"
    & node.exe $audit --check-startup trial $globalFile | Out-Null
    if ($LASTEXITCODE -ne 0) { throw '当前不是已验证的首槽开局状态。试玩已停止，请保留原存档。' }
    if ($ResumeSequence -and !$ResumeRound) { throw '请选择对应的续玩轮次。' }
    if ($ResumeRound) {
        $src = Join-Path $homeDir "round-$ResumeRound"
        Assert-OrdinaryPath "$src\build.txt"
        $sourceBuild = if ($ReplayThorFixture) { 'ADAD583AEF3E51BB395A54BCB8117CD76EBA01AA7A371CAB969E2A05C181F391' } else { $trialHash }
        if ([IO.File]::ReadAllText("$src\build.txt") -cne $sourceBuild) { throw '续玩需要同一版本。' }
        $receipt = if ($ResumeSequence) {
            Get-Item -LiteralPath (Join-Path $src ('active-receipt-{0:D8}.json' -f $ResumeSequence))
        } else {
            Get-ChildItem -LiteralPath $src -File | Where-Object Name -CMatch '^active-receipt(-[0-9]{8})?\.json$' |
                Sort-Object Name -Descending | Select-Object -First 1
        }
        if (!$receipt) { throw '找不到可验证的检查点。' }
        Assert-OrdinaryPath $receipt.FullName
        $digest = & node.exe $verifyReceipt --preflight $ResumeRound $receipt.Name $globalFile
        if ($LASTEXITCODE -or $digest -cnotmatch '^[A-F0-9]{64}$') { throw '检查点未通过独立验证，已停止。' }
        Assert-Hash $receipt.FullName $digest
        if ($ReplayThorFixture -and $digest -cne '20D6149967F1D56D82EB3C9F1FF2BEBC1659F415F4DFE20F87E46ED0F2502989') {
            throw '隔离回放样本发生变化。'
        }
        if ($ContinueTrial -and $expectedReceipt -cne $digest) { throw '上次试玩检查点已变化。' }
    }
    Write-Host '首岛试玩环境检查通过。'
    if ($CheckOnly) { return }
    $id = [guid]::NewGuid().ToString('N')
    $round = Join-Path $homeDir "round-$id"
    $dir = New-Item -ItemType Directory -Path "$round\before\saves\Release"
    $before = Join-Path $dir.FullName 'global-v35'
    $fingerprint = (Get-FileHash -LiteralPath $globalFile).Hash
    [IO.File]::Copy($globalFile,$before)
    Assert-Hash $before $fingerprint
    [IO.File]::Copy($dll,"$round\original.bin")
    Assert-Hash "$round\original.bin" $original
    Write-NewText "$round\build.txt" $trialHash
    if ($ResumeRound) {
        Write-NewText "$round\active-resume.txt" "$ResumeRound $digest"
    } else {
        Write-NewText "$round\active-start.txt" $id
        if ($SmokeTest) { Write-NewText "$round\auto-choice.txt" $id }
    }
    if ($SmokeTest) { Write-Host "round-$id" }
    $request = "$id $fingerprint"
    $process = $null
    $launched = $false
    $verified = $false
    Write-NewText $journal $request
    try {
        Write-NewText $control $request
        Set-PluginCopy $candidate $original $trialHash
        Assert-Idle
        $start = [DateTime]::UtcNow
        if (!$ResumeRound -and !$SmokeTest) {
            Write-Host '等轮播停在五岛战役，再确认五岛卡片、难度及外观。请勿选择其他战役。'
        }
        Write-Host '正在启动隔离试玩，保持游戏在前台。请勿关闭此窗口。'
        Start-Process -FilePath "$steam\steam.exe" -ArgumentList '-applaunch 701160' -WindowStyle Hidden
        $launched = $true
        do {
            Start-Sleep -Milliseconds 300
            $instances = @(Get-Process -Name KingdomTwoCrowns -ErrorAction SilentlyContinue)
            if ($instances.Count -gt 1 -or [DateTime]::UtcNow -gt $start.AddMinutes(4)) { throw '游戏启动超时或有多个游戏进程。' }
        } until ($instances.Count -eq 1)
        $process = $instances[0]
        if ($process.Path -ine "$game\KingdomTwoCrowns.exe" -or $process.StartTime.ToUniversalTime() -lt $start -or
            $process.SessionId -ne $client[0].SessionId -or
            (Get-CimInstance Win32_Process -Filter "ProcessId=$($process.Id)" -Property ParentProcessId).ParentProcessId -ne $client[0].Id) {
            throw '进程身份无法确认。'
        }
        $verified = $true
        $ready = $false
        $cleanRun = $false
        $saved = $false
        while (!$process.WaitForExit(400)) {
            $raw = Read-TrialLog
            if ($raw -match 'installation failed|Profile drill (failed|natural rejected)|entry failure|\[Error|Exception') { throw '隔离启动或场景检查失败。' }
            if ($VerifyHud -and $raw.Contains('Campaign HUD unavailable')) { throw '信息层运行检查失败。' }
            if ($raw.Contains('Chainloader startup complete') -and !$raw.Contains('Profile drill installed routes=6')) { throw '未加载隔离保护。' }
            if ($raw.Contains('Profile drill active playable PASS')) {
                if (!$ResumeRound -and ($raw -notmatch 'Profile drill entry five confirmed=true backup=true difficulty=([0-4])' -or
                    !$raw.Contains("carousel private confirmed five=true difficulty=$($Matches[1])") -or
                    !$raw.Contains('active layout=True stage=matched island=1') -or
                    !$raw.Contains('active generated new=true local=true'))) { throw '未核实五岛入口及生成记录。' }
                if (!$raw.Contains('Profile drill travel authenticated=True')) { throw '战役身份未通过验证。' }
                $entry = if ($ResumeRound) { 'active restart PASS' } else { 'active chests visible=True' }
                if (!$raw.Contains('Profile drill IO PASS routes=6') -or !$raw.Contains($entry) -or
                    !$raw.Contains('owner verification passed: targets=19;')) { throw '未通过首岛启动检查。' }
                if (!$ready) {
                    if ($SmokeTest) {
                        $saveDeadline = [DateTime]::UtcNow.AddMinutes(8 * $Saves)
                        if ($VerifyClaim) { $saveDeadline = $saveDeadline.AddMinutes(6) }
                        Write-Host '五岛战役身份已核验。正在自动等候自然保存，请保持前台，完成后游戏会自动退出。'
                    } else { Write-Host '五岛战役身份已核验。F6 打开人数与地图，试完请正常退出游戏。' }
                }
                $ready = $true
                if ($VerifyMiriam -and $raw -match 'active artifacts stage=\S+ ready=False failed=True') {
                    throw '首岛神器落位失败，无法完成交互与施法验证。'
                }
                if ($VerifyPillar -and $raw.Contains('active thor test stop=') -and
                    ($VerifyClaim -or !$raw.Contains('active thor test pillar=true paid=true changed=true'))) {
                    if ($raw.Contains('active thor test pillar=true paid=true changed=true')) {
                        throw '符文柱扣款通过，后续解谜或领取验证中止。'
                    }
                    throw '符文柱实付验证未通过。'
                }
                if ($VerifyHammer -and $raw.Contains('active thor cast stop=')) { throw '领取后落雷或冷却验证失败。' }
                if ($SmokeTest -and [DateTime]::UtcNow -gt $saveDeadline) { throw '等待交互、自然保存和读回超时。' }
                if (!$SmokeTest) {
                    if (!$saved -and $raw.Contains('active checkpoint PASS')) {
                        Write-Host '已生成隔离检查点。退出后将校验续玩记录。'
                        $saved = $true
                    }
                    continue
                }
                if ([regex]::Matches($raw,'Profile drill natural (subsequent )?PASS').Count -ge $Saves -and
                    [regex]::Matches($raw,'active checkpoint PASS').Count -ge $Saves) {
                    if ($VerifyHud -and ($raw -notmatch 'Campaign HUD drawn population=True map=True split=(True|False) cjk=True transparent=true cooldowns=3/[03]')) { continue }
                    if ($VerifyMiriam) {
                        if ($raw -match 'active miriam (missing|requested=False attempt=12)|ruler selected=False stage=ice-' -or
                            [DateTime]::UtcNow -gt $saveDeadline) { throw '米莉娅姆连续施法验证失败。' }
                        $firstCast = $raw.IndexOf('active miriam verified=1 visible=true cooldown=true')
                        $secondCast = $raw.IndexOf('active miriam verified=2 visible=true cooldown=true')
                        if ($firstCast -lt 0 -or $secondCast -le $firstCast) { continue }
                    }
                    if ($VerifyPillar) {
                        $paid = $raw.IndexOf('active thor test pillar=true paid=true changed=true')
                        if ([DateTime]::UtcNow -gt $saveDeadline) { throw '符文柱实付或保存超时。' }
                        if ($paid -lt 0 -or $raw.LastIndexOf('active checkpoint PASS') -le $paid) { continue }
                        if ($VerifyClaim) {
                            $claim = $raw.IndexOf('active thor claimed=true native=true equipment=true')
                            if ($claim -lt $paid -or $raw.LastIndexOf('active checkpoint PASS') -le $claim) { continue }
                            if ($VerifyHammer -and $raw.IndexOf('active thor cast PASS keys=2 lightning=2 naturalCooldown=true') -le $claim) { continue }
                        }
                    }
                    $saved = $true
                    break
                }
            }
            if (!$ready -and [DateTime]::UtcNow -gt $process.StartTime.ToUniversalTime().AddMinutes(5)) { throw '未在规定时间进入首岛。' }
            if ($ready -and $SmokeTest -and [DateTime]::UtcNow -gt $saveDeadline) { throw '已进入首岛，等待自然保存和读回超时。' }
        }
        if (!$ready) { throw '游戏已在首岛就绪前退出。' }
        if ($SmokeTest -and !$saved) { throw '试玩自动检查未完成首次自然保存与读回。' }
        $cleanRun = $true
    } finally {
        if ($verified -and !$process.HasExited) {
            [void]$process.CloseMainWindow()
            if (!$process.WaitForExit(30000)) {
                Write-Host '等待游戏正常退出，存档锁仍在。'
                $process.WaitForExit()
            }
        }
        if (!$launched -or ($process -and $process.HasExited)) {
            Restore-Trial $request
            if ($verified -and (Test-Path -LiteralPath $log)) { [IO.File]::Copy($log,"$round\trial.log") }
            Test-Archive $before $globalFile
            Confirm-AfterExit $before $request
            Write-Host '退出后两次复查正式十个槽位与共享字段均一致。'
            if ($verified -and $ready -and $cleanRun -and !$SmokeTest -and $process.ExitCode -eq 0) {
                $last = Get-ChildItem -LiteralPath $round -File | Where-Object Name -CMatch '^active-receipt-[0-9]{8}\.json$' |
                    Sort-Object Name -Descending | Select-Object -First 1
                if ($last) {
                    $hash = & node.exe $verifyReceipt --preflight $id $last.Name $globalFile
                    if ($LASTEXITCODE -or $hash -cnotmatch '^[A-F0-9]{64}$') { throw '最新检查点未通过核验，保留上次续玩记录。' }
                    Assert-Hash $last.FullName $hash
                    $seq = [int]$last.BaseName.Substring(15)
                    $pointer = Join-Path $homeDir 'five-last.txt'
                    $next = Join-Path $homeDir "five-last-$id.tmp"
                    Write-NewText $next "$id $seq $hash $trialHash"
                    if (Test-Path -LiteralPath $pointer) {
                        Assert-OrdinaryPath $pointer
                        [IO.File]::Replace($next, $pointer, "$round\previous-trial.txt")
                    } else { [IO.File]::Move($next,$pointer) }
                    Write-Host '已核验隔离进度。双击“五岛续玩.cmd”继续。'
                } else { Write-Warning '本轮没有可用的自然保存，原续玩记录未变。' }
            }
        } else {
            Write-Warning '启动状态未确认，请退出游戏后再次双击恢复。'
        }
    }
} finally {
    foreach ($handle in $handles) { $handle.Dispose() }
    $lease.Dispose()
}
if ($SmokeTest -and !$CheckOnly -and $cleanRun -and $saved) {
    [pscustomobject]@{ TrialRound = $id; TrialBuild = $trialHash }
}

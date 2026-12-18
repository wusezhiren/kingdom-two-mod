param(
    [ValidateNotNullOrEmpty()][string]$GameDir = 'C:/Program Files (x86)/Steam/steamapps/common/Kingdom Two Crowns',
    [string]$Dotnet = "$HOME/.dotnet-sdk-8/dotnet.exe"
)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'Landmarks.csproj'
& $Dotnet run --project $project -c Release
if ($LASTEXITCODE) { throw 'landmark scenario tests' }
& $Dotnet build $project -c Release "-p:GameDir=$GameDir" -v:q
if ($LASTEXITCODE) { throw 'landmark interop build' }

# Check actual DLL calls without loading the game or invoking any Unity methods.
Add-Type -Path "$GameDir/BepInEx/core/Mono.Cecil.dll"
$game = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$GameDir/BepInEx/interop/Assembly-CSharp.dll")
$compiled = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$PSScriptRoot/bin/Release/net6.0/Landmarks.dll")
try {
    # Track installed campaigns even though the HUD itself must not depend on their indices.
    $expected = @{
        'BiomeHolder/Biomes' = 'Invalid,OakAndBirch,Shogun,Deadlands,Norselands,K80sOakAndBirch,Greece,Egypt,NumberOfBiomes'
        'DlcType' = 'NorseLands,CallOfOlympus,RegentsRoyalWardrobe,ArchonsRoyalWardrobe,DecennialRoyalWardrobe,Egypt'
        'ChallengeData/ChallengeType' = 'None,SkullIsland,PlagueIsland,DireIsland,TradeRoutes,DailyChallengeIsland,Rulerversary,SpringEdict'
    }
    foreach ($name in $expected.Keys) {
        $enum = $game.MainModule.GetType($name)
        if (!$enum.IsEnum -or (($enum.Fields | Where-Object HasConstant).Name -join ',') -cne $expected[$name]) {
            throw "Review installed campaign coverage for $name"
        }
    }
    Write-Output 'PASS: installed biome, DLC and challenge inventory'
    $fixture = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$PSScriptRoot/bin/Release/net8.0/Landmarks.dll")
    try {
        foreach ($name in 'SteedType','Hermit/HermitType','Statue/Deity','Portal/Type','ItemOfPower/ItemType',
            'Portal/State','CurrencyType','TechnologyAge','Boat/State','TimeStatue/Status','UnlockNewRulerStatue/Status',
            'CerberusPuzzleController/CerberusPuzzleControllerState') {
            $native = $game.MainModule.GetType($name)
            $local = $fixture.MainModule.GetType($name)
            $actual = @($native.Fields | Where-Object HasConstant | ForEach-Object { "$($_.Name)=$($_.Constant)" })
            $mock = @($local.Fields | Where-Object HasConstant | ForEach-Object { "$($_.Name)=$($_.Constant)" })
            if (!$native.IsEnum -or !$local.IsEnum -or (Compare-Object $actual $mock -CaseSensitive)) {
                throw "Update HUD coverage for $name"
            }
        }
        Write-Output 'PASS: landmark fixture matches 12 installed enum names and values'
    } finally { $fixture.Dispose() }
    $types = $compiled.MainModule.GetTypes() | Where-Object FullName -Like 'KingdomThreeIslands.Adapters.CampaignLandmarks*'
    $il = $types.Methods.Body.Instructions
    $writes = $il | Where-Object {
        ($_.OpCode.Name -in 'stfld', 'stsfld' -and $_.Operand.DeclaringType.Scope.Name -ne 'Landmarks.dll') -or
        $_.OpCode.Name -match '^(stind|stobj|cpobj|cpblk|initblk|calli)'
    }
    if ($writes) { throw "Unexpected write or indirect call $writes" }
    $allowed = @(
        'Behaviour.get_isActiveAndEnabled', 'Component.get_gameObject', 'Component.get_transform',
        'GameObject.get_activeInHierarchy', 'GameObject.get_scene', 'GameObject.GetComponentInChildren',
        'Object.FindObjectsByType', 'Object.GetInstanceID', 'Object.op_Equality', 'Object.op_Inequality',
        'Renderer.get_enabled', 'Transform.get_position', 'Scene.get_handle', 'Scene.get_isLoaded',
        'Scene.IsValid', 'SceneHandle.op_Equality', 'SceneHandle.op_Implicit', 'SceneManager.GetActiveScene',
        'Il2CppArrayBase`1.get_Length', 'Il2CppArrayBase`1.GetEnumerator'
    )
    $calls = $il | Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] } |
        ForEach-Object { $_.Operand } | Sort-Object FullName -Unique
    $fields = 0
    foreach ($call in $calls) {
        $scope = $call.DeclaringType.Scope.Name
        if ($scope -in 'Landmarks.dll', 'System.Runtime', 'System.Collections') { continue }
        if ($scope -eq 'Assembly-CSharp') {
            $type = $game.MainModule.GetType($call.DeclaringType.FullName)
            $method = $type.Methods | Where-Object Name -EQ $call.Name
            $ops = $method.Body.Instructions.Operand.Name
            if (!$method.IsGetter -or $type.Name -match 'Save|Slot|Profile' -or
                !($ops -match '^il2cpp_field_(get_offset|static_get_value)$') -or ($ops -match 'il2cpp_runtime_invoke')) {
                throw "Expected a field read, found $call"
            }
            $fields++
            continue
        }
        if ($scope -notin 'UnityEngine.CoreModule', 'Il2CppInterop.Runtime' -or
            "$($call.DeclaringType.Name).$($call.Name)" -notin $allowed) {
            throw "Unapproved external call $call"
        }
    }
    if (!$fields) { throw 'No game field reads found' }
    Write-Output "PASS: inspected $fields game field getters and allowed Unity reads"
}
finally {
    $compiled.Dispose()
    $game.Dispose()
}

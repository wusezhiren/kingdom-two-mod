param(
    [string]$GameDir = 'C:/Program Files (x86)/Steam/steamapps/common/Kingdom Two Crowns',
    [string]$Dll = "$PSScriptRoot/../../src/CampaignHud/bin/Release/net6.0/KingdomCampaignHud.dll"
)
$ErrorActionPreference = 'Stop'
Add-Type -Path "$GameDir/BepInEx/core/Mono.Cecil.dll"
$game = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$GameDir/BepInEx/interop/Assembly-CSharp.dll")
$hud = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $Dll).Path)
try {
    $module = $hud.MainModule
    if ($hud.Name.Name -cne 'KingdomCampaignHud' -or $module.AssemblyReferences.Name -match 'Harmony|KingdomThreeIslands') {
        throw 'Check the standalone HUD and its references'
    }
    # The one save-related symbol is a static loading flag, never a save object.
    foreach ($type in $module.GetTypeReferences()) {
        if ($type.FullName -match '^System\.IO\.|^System\.Net\.' -or
            ($type.Scope.Name -eq 'Assembly-CSharp' -and $type.FullName -match 'Biome|DLC|Campaign|Challenge|Save|Slot|Profile|Filer' -and
                $type.FullName -cne 'IslandSaveData')) { throw "Unexpected HUD dependency $type" }
    }
    $properties = 'ProgramDirector.get_state','Game.get_state','Game.get_InPlayableState','Level.get_isGenerating'
    $reads = 0
    foreach ($ref in $module.GetMemberReferences() | Where-Object { $_.DeclaringType.Scope.Name -eq 'Assembly-CSharp' }) {
        $type = $game.MainModule.GetType($ref.DeclaringType.GetElementType().FullName)
        $name = "$($type.Name).$($ref.Name)"
        $getter = @($type.Methods | Where-Object Name -CEQ $ref.Name)
        if ($getter.Count -ne 1 -or !$getter[0].IsGetter -or $getter[0].Parameters.Count -ne 0 -or
            ($type.Name -eq 'IslandSaveData' -and $name -cne 'IslandSaveData.get__poppingObjectsToScene_k__BackingField')) {
            throw "Unexpected game access $ref"
        }
        $ops = $getter[0].Body.Instructions.Operand.Name
        if ($name -cnotin $properties -and (($ops -match 'il2cpp_runtime_invoke') -or
            !($ops -match '^il2cpp_field_(get_offset|static_get_value)$'))) { throw "Review game getter $name" }
        $reads++
    }
    if (!$reads) { throw 'Missing game reads' }
    $rewired = @(
        'ReInput.get_isReady','ReInput.get_players','Player.get_id','Player.get_controllers',
        'PlayerHelper.GetPlayer','PlayerHelper.GetPlayerIds','ControllerHelper.get_joystickCount',
        'ControllerHelper.get_hasKeyboard','ControllerHelper.get_Joysticks','ControllerHelper.ContainsController',
        'ControllerHelper.GetLastActiveController','Controller.get_enabled','Controller.get_isConnected',
        'Controller.GetTemplate','Controller.get_type'
    )
    foreach ($ref in $module.GetMemberReferences() | Where-Object {
        $_ -is [Mono.Cecil.MethodReference] -and $_.DeclaringType.Scope.Name -eq 'Rewired_Core'
    }) {
        if ("$($ref.DeclaringType.Name).$($ref.Name)" -cnotin $rewired) {
            throw "Unexpected input access $ref"
        }
    }
    $allowed = @(
        'Input.GetKey','Input.GetKeyDown','GameObject.GetComponentInChildren','Component.GetComponentsInChildren','Object.GetInstanceID',
        'Object.FindObjectsByType','Resources.FindObjectsOfTypeAll','SceneManager.GetActiveScene','Scene.IsValid',
        'GUI.Label','GUI.set_depth','GUI.set_matrix','GUI.set_color',
        'GUI.set_contentColor','GUIStyle.set_fontSize','GUIStyle.set_font','GUIStyle.set_alignment',
        'GUIStyle.set_wordWrap','GUIStyleState.set_textColor','GUIStyleState.set_background','Font.CreateDynamicFontFromOSFont','Font.HasCharacter',
        'Mathf.RoundToInt','MonoBehaviour..ctor','GUIStyle..ctor','Color..ctor','Rect..ctor'
    )
    foreach ($method in $module.GetTypes().Methods | Where-Object HasBody) {
        foreach ($i in $method.Body.Instructions) {
            $r = $i.Operand
            if ($i.OpCode.Name -in 'calli','cpblk','initblk' -or
                ($i.OpCode.Name -in 'stfld','stsfld','ldflda','ldsflda' -and $r.DeclaringType.Scope.Name -ne $module.Name)) {
                throw "External store or indirect access in $method"
            }
            if ($r -isnot [Mono.Cecil.MethodReference] -or $r.DeclaringType.Scope.Name -notlike 'UnityEngine.*') { continue }
            $name = "$($r.DeclaringType.Name).$($r.Name)"
            if ($name -cin $allowed -or $r.Name -cmatch '^(get_|op_)') { continue }
            # Only the plugin-owned overlay and fallback font are destroyed.
            if ($name -ceq 'Object.Destroy' -and $i.Previous.OpCode.Name -eq 'ldfld' -and
                $i.Previous.Operand.DeclaringType.FullName -ceq $method.DeclaringType.FullName -and
                "$($method.DeclaringType.Name).$($method.Name).$($i.Previous.Operand.Name)" -cin
                'HudPlugin.Unload.overlay','HudController.StopHud.fallback') { continue }
            throw "Unexpected Unity call $name"
        }
    }
    Write-Output "PASS HUD assembly: $reads game getters, no campaign or save content references, checked Unity calls"
} finally {
    $hud.Dispose()
    $game.Dispose()
}

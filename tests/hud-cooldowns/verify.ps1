param(
    [string]$GameDir = 'C:/Program Files (x86)/Steam/steamapps/common/Kingdom Two Crowns'
)
$ErrorActionPreference = 'Stop'
Add-Type -Path "$GameDir/BepInEx/core/Mono.Cecil.dll"
$module = [Mono.Cecil.ModuleDefinition]::ReadModule("$GameDir/BepInEx/interop/Assembly-CSharp.dll")
try {
    $ids = 'None ThorItem HelItem HeimdalItem LokiItem HephaestusHammer HermesStaff ArtemisBow MedusaShield StaffOfRa BookOfTheDead FlailOfAnubus ScepterOfKhonsu Total' -split ' '
    $values = @($module.GetType('ItemOfPower/ItemType').Fields | Where-Object HasConstant)
    if ($values.Count -ne $ids.Length) { throw 'Unexpected artifact inventory' }
    for ($i = 0; $i -lt $ids.Length; $i++) {
        if ($values[$i].Name -cne $ids[$i] -or $values[$i].Constant -ne $i) { throw "Unexpected item ID $i" }
    }
    $types = @{
        'ItemOfPower' = @{
            'itemType' = 'ItemOfPower/ItemType'
            '_player' = 'Player'
            '_itemCooldown' = 'System.Single'
            '_nextActivationTime' = 'System.Single'
        }
        'Rulers.ItemBasedRulerAbility' = @{
            '_rider' = 'Rider'
            '_itemOfPower' = 'ItemOfPower'
            '_CurrentItemType_k__BackingField' = 'ItemOfPower/ItemType'
        }
    }
    foreach ($type in $types.Keys) {
        foreach ($field in $types[$type].Keys) {
            $property = $module.GetType($type).Properties | Where-Object Name -ceq $field
            $read = $property.GetMethod.Body.Instructions.Operand.Name
            if ($property.PropertyType.FullName -cne $types[$type][$field] -or
                "NativeFieldInfoPtr_$field" -cnotin $read -or
                'il2cpp_field_get_offset' -cnotin $read -or 'il2cpp_runtime_invoke' -cin $read) {
                throw "Unexpected wrapped field $type.$field"
            }
        }
    }
    Write-Output 'PASS DLC artifact enum and 7 native field reads'
} finally { $module.Dispose() }
& node.exe "$PSScriptRoot/verify-assets.cjs" "$GameDir/KingdomTwoCrowns_Data"
if ($LASTEXITCODE -ne 0) { throw 'DLC artifact prefab verification failed' }

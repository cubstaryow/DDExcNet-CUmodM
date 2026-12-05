param([string]$GameDir='L:/SteamLibrary/steamapps/common/Casualties Unknown')
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$original=Join-Path $root 'Resources/Original'
$original=[IO.Path]::GetFullPath($original)
Add-Type -Path "$GameDir/BepInEx/core/Mono.Cecil.dll"
$module=[Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $root 'bin/SingleFile/EnhancedTools.Rewrite.dll'))
try {
 $files=@(Get-ChildItem -LiteralPath $original -Recurse -File | Where-Object Extension -ne '.dll')
 foreach($file in $files) {
  $relative=$file.FullName.Substring($original.Length+1).Replace('\','/')
  $name="EnhancedTools.Files/$relative"
  $resource=$module.Resources | Where-Object Name -eq $name
  if(!$resource){throw "Missing embedded resource: $name"}
  $sha=[Security.Cryptography.SHA256]::Create()
  try {
   $expected=[Convert]::ToBase64String($sha.ComputeHash([IO.File]::ReadAllBytes($file.FullName)))
   $actual=[Convert]::ToBase64String($sha.ComputeHash($resource.GetResourceData()))
   if($expected -ne $actual){throw "Resource bytes differ: $relative"}
  } finally {$sha.Dispose()}
 }
 $loader=$module.Types | Where-Object FullName -eq 'EnhancedTools.PluginResources'
 $calls=@($loader.Methods | ForEach-Object {$_.Body.Instructions} | Where-Object {$_.OpCode.Name -eq 'call'} | ForEach-Object {$_.Operand.Name})
 if($calls -notcontains 'LoadEmbeddedSprite' -or $calls -notcontains 'LoadEmbeddedAudio'){throw 'Missing embedded resource loader'}
 if($calls -contains 'LoadSpriteFromPluginFolder' -or $calls -contains 'LoadAudioFromPluginFolder'){throw 'External resource loader in single-file build'}
 foreach($type in $module.Types) {
  foreach($method in $type.Methods) {
   if(!$method.HasBody){continue}
   foreach($i in $method.Body.Instructions) {
    if($i.OpCode.Name -eq 'ldstr' -and $i.Operand -match '^(images|assets)/') {
     if(!($module.Resources | Where-Object Name -eq "EnhancedTools.Files/$($i.Operand)")){throw "Unresolved runtime asset: $($i.Operand)"}
    }
   }
  }
 }
 if(!($module.Resources | Where-Object Name -eq 'EnhancedTools.Files/zh-CN.json')){throw 'Missing Chinese overlay'}
 "PASS single-file: $($files.Count) original files embedded byte-for-byte; runtime image/audio references resolved; Chinese locale discoverable"
} finally {$module.Dispose()}

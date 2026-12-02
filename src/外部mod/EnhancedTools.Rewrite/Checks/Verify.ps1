param([string]$GameDir='L:/SteamLibrary/steamapps/common/Casualties Unknown', [string]$OriginalDir)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (!$OriginalDir) { $OriginalDir = Join-Path $root 'Resources/Original' }
Add-Type -Path "$GameDir/BepInEx/core/Mono.Cecil.dll"
$baseline = Get-Content -Raw (Join-Path $PSScriptRoot 'original-contract.json') | ConvertFrom-Json -AsHashtable
$new=[Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $root 'bin/Release/EnhancedTools.Rewrite.dll'))
try {
 $components=@('ET-structure.png','ET-textile.png','ET-electrical.png','ET-precision.png')
 $locales=@(Get-ChildItem (Join-Path $root 'Resources/Locales') -Filter '*.json')
 if($baseline.resources.Count + $components.Count + $locales.Count -ne $new.Resources.Count){throw 'Unexpected resource count'}
 foreach($locale in $locales){
  $embedded=$new.Resources | Where-Object Name -eq "EnhancedTools.Locales.$($locale.Name)"
  if(!$embedded){throw "Missing locale: $($locale.Name)"}
  $text=[Text.Encoding]::UTF8.GetString($embedded.GetResourceData())
  if($text -ne [IO.File]::ReadAllText($locale.FullName)){throw 'Locale bytes changed'}
  $data=$text | ConvertFrom-Json
  foreach($id in @('structure','textile','electrical','precision','structure.mk2','textile.mk2','electrical.mk2','precision.mk2')){
   if(!$data.item."dden.et.$id" -or !$data.item."dden.et.${id}dsc"){throw "Missing component locale: $id"}
   if($data.item."dden.et.$id" -match ' / '){throw 'Bilingual name shown simultaneously'}
  }
 }
 foreach($name in $components){
  $embedded=$new.Resources | Where-Object Name -eq "EnhancedTools.Components.$name"
  if(!$embedded){throw "Missing component resource: $name"}
  $sha=[Security.Cryptography.SHA256]::Create()
  try {
   $bytes=[IO.File]::ReadAllBytes((Join-Path $root "Resources/Components/$name"))
   if([Convert]::ToBase64String($sha.ComputeHash($bytes)) -ne [Convert]::ToBase64String($sha.ComputeHash($embedded.GetResourceData()))){throw "Component bytes changed: $name"}
  } finally {$sha.Dispose()}
 }
 foreach($entry in $baseline.resources.GetEnumerator()){
  $n=$new.Resources | Where-Object Name -eq $entry.Key
  if(!$n){throw "Missing legacy resource: $($entry.Key)"}
  $sha=[Security.Cryptography.SHA256]::Create()
  try {if([Convert]::ToBase64String($sha.ComputeHash($n.GetResourceData())) -ne $entry.Value){throw "Changed legacy resource: $($entry.Key)"}}finally{$sha.Dispose()}
 }
 foreach($dir in @('images','assets')){Get-ChildItem (Join-Path $OriginalDir $dir) -File -Recurse | ForEach-Object {$base=[IO.Path]::GetFullPath($OriginalDir);$rel=$_.FullName.Substring($base.Length+1);$out=Join-Path $root "bin/Release/$rel";if(!(Test-Path -LiteralPath $out) -or (Get-FileHash -LiteralPath $_.FullName).Hash -ne (Get-FileHash -LiteralPath $out).Hash){throw "Missing/changed external resource: $rel"}}}
 $oldIds=@($baseline.itemStrings)
 $newIds=@(($new.Types | Where-Object FullName -eq 'EnhancedTools.CustomItems').Methods | ForEach-Object {$_.Body.Instructions} | Where-Object {$_.OpCode.Name -eq 'ldstr'} | ForEach-Object Operand)
 if(Compare-Object ($oldIds | Sort-Object) ($newIds | Sort-Object)){throw 'Item registration string contract changed'}
 'PASS embedded resource names/bytes, external assets paths/bytes, item registration strings'
} finally {$new.Dispose()}

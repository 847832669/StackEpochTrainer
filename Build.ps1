[CmdletBinding()]
param([string]$GamePath = (Join-Path ${env:ProgramFiles(x86)} 'Steam\steamapps\common\StackEpoch'), [string]$BepInExCore)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $GamePath -PathType Container)) { throw 'Game directory not found. Pass -GamePath with the Steam installation folder for Stack Epoch.' }
$game = (Resolve-Path -LiteralPath $GamePath).ProviderPath
$managed = Join-Path $game 'StackEpoch_Data\Managed'
$core = if ($BepInExCore) { $BepInExCore } else { Join-Path $game 'BepInEx\core' }
if (-not (Test-Path -LiteralPath (Join-Path $core 'BepInEx.dll') -PathType Leaf)) { throw 'BepInEx 5 core not found. Set -BepInExCore to an extracted BepInEx\core directory or install BepInEx in the game folder.' }
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$refs = foreach ($name in @('mscorlib','System','System.Core','netstandard','UnityEngine','UnityEngine.CoreModule','UnityEngine.InputLegacyModule','UnityEngine.IMGUIModule','UnityEngine.TextRenderingModule','UnityEngine.UI','Unity.Localization','Assembly-CSharp')) {
    '/reference:' + (Resolve-Path -LiteralPath (Join-Path $managed "$name.dll")).ProviderPath
}
$refs += foreach ($name in @('BepInEx','0Harmony')) {
    '/reference:' + (Resolve-Path -LiteralPath (Join-Path $core "$name.dll")).ProviderPath
}
New-Item -ItemType Directory -Force (Join-Path $PSScriptRoot 'dist') | Out-Null
$output = Join-Path $PSScriptRoot 'dist\StackEpochTrainer.dll'
$sources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' -File | Sort-Object Name | Select-Object -ExpandProperty FullName)
& $csc /nologo /noconfig /nostdlib+ /target:library /optimize+ /warnaserror+ "/out:$output" $refs $sources
if ($LASTEXITCODE -ne 0) { throw "Trainer compilation failed (exit $LASTEXITCODE)." }
Write-Output $output

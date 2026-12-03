[CmdletBinding()]
param([string]$GamePath = (Join-Path ${env:ProgramFiles(x86)} 'Steam\steamapps\common\StackEpoch'))
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $GamePath -PathType Container)) { throw 'Game directory not found. Pass -GamePath with the Steam installation folder for Stack Epoch.' }
$game = (Resolve-Path -LiteralPath $GamePath).ProviderPath
if (Get-Process -Name StackEpoch -ErrorAction SilentlyContinue) { throw 'Close StackEpoch before uninstalling.' }
if (-not (Test-Path -LiteralPath (Join-Path $game 'StackEpoch.exe') -PathType Leaf)) { throw 'StackEpoch.exe not found.' }
$plugin = Join-Path $game 'BepInEx\plugins\StackEpochTrainer.dll'
if (Test-Path -LiteralPath $plugin -PathType Leaf) {
    Remove-Item -LiteralPath $plugin
    Write-Output "Removed: $plugin"
} else {
    Write-Output 'Trainer is not installed.'
}
Write-Output 'BepInEx and its configs were kept. No save or original game file was changed.'

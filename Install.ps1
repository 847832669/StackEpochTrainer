[CmdletBinding()]
param(
    [string]$GamePath = (Join-Path ${env:ProgramFiles(x86)} 'Steam\steamapps\common\StackEpoch'),
    [switch]$Update
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $GamePath -PathType Container)) { throw 'Game directory not found. Pass -GamePath with the Steam installation folder for Stack Epoch.' }
$game = (Resolve-Path -LiteralPath $GamePath).ProviderPath
$assembly = Join-Path $game 'StackEpoch_Data\Managed\Assembly-CSharp.dll'
$targetHash = 'F38A58D440A93D28F11D469D3AAABEA00C723C222ED642AF6B17938D6712B2B9'
$loaderHash = '82F9878551030F54657792C0740D9D51A09500EEAE1FBA21106B0C441E6732C4'
$loaderUrl = 'https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.5/BepInEx_win_x64_5.4.23.5.zip'
$pluginName = 'StackEpochTrainer.dll'
$plugin = Join-Path $PSScriptRoot "dist\$pluginName"
if ($game -match '[^\x00-\x7F]') { throw 'Use an ASCII-only game folder path. This Unity Mono build fails to initialize Harmony from non-ASCII paths.' }
if (-not (Test-Path -LiteralPath (Join-Path $game 'StackEpoch.exe') -PathType Leaf)) { throw 'StackEpoch.exe not found.' }
if ((Get-FileHash -LiteralPath $assembly -Algorithm SHA256).Hash -ne $targetHash) { throw 'Unsupported game build. Expected the verified Steam build 26936935 (1.1.261126). Nothing installed.' }
if (-not (Test-Path -LiteralPath $plugin -PathType Leaf)) { throw 'Missing compiled plugin.' }

$loaderDir = Join-Path $game 'BepInEx'
$core = Join-Path $loaderDir 'core\BepInEx.dll'
$doorstopDll = Join-Path $game 'winhttp.dll'
$doorstopIni = Join-Path $game 'doorstop_config.ini'
$pluginDir = Join-Path $loaderDir 'plugins'
$dest = Join-Path $pluginDir $pluginName
if (Test-Path -LiteralPath $dest) {
    if ((Get-FileHash -LiteralPath $dest).Hash -eq (Get-FileHash -LiteralPath $plugin).Hash) {
        Write-Output "Trainer is already installed: $dest"
        return
    }
    $knownPrevious = @{
        '18E5524BD8B292FB680629E36ADF5D4425CD6C7ED90C35B535804363AE1D29E0' = '1.0.0'
        'D0C9495605107BDAE9B222482E1A7678BB63C724A165CAD697AB4D61250105D4' = '1.1.0'
        'E71FF6F2FFB09B6F84B5E93E8EF8EF83523BAAB2CBF25FC035EBB13C83F09ECD' = '1.2.0'
        '5B49866906305300158D51A116F50B51CE1C8648D65BDBF02400A1EE56C1CFDE' = '1.3.0'
        'FE17BEEFB23BCB4ED322ECE5693F000A98B8861535E67D73F772A33E2E84C53D' = '1.4.0'
        '85CDA5CB1034C99C4A771FEDF6F5B0F45F6FF6D084793B0138FF1F6FB925DE09' = '1.4.1'
    }
    $previousVersion = $knownPrevious[(Get-FileHash -LiteralPath $dest).Hash]
    if (-not $Update -or -not $previousVersion) {
        throw "A different plugin is already at $dest. Use -Update for an official 1.0.0 through 1.4.1 release, or back up the DLL before replacing a custom build."
    }
    if (Get-Process -Name StackEpoch -ErrorAction SilentlyContinue) { throw 'Close StackEpoch before upgrading the trainer.' }
    $backupDir = Join-Path $loaderDir 'trainer-backups'
    New-Item -ItemType Directory -Force -Path $backupDir | Out-Null
    $backup = Join-Path $backupDir ('StackEpochTrainer-' + $previousVersion + '-' + [Guid]::NewGuid().ToString('N') + '.bak')
    $pending = Join-Path $pluginDir ('StackEpochTrainer-' + [Guid]::NewGuid().ToString('N') + '.tmp')
    try {
        [IO.File]::Copy($plugin, $pending)
        [IO.File]::Replace($pending, $dest, $backup)
    } finally {
        if ([IO.File]::Exists($pending)) { [IO.File]::Delete($pending) }
    }
    Write-Output "Updated: $dest"
    Write-Output "Previous DLL: $backup"
    Write-Output 'Restart StackEpoch. Click Trainer in the upper-right corner.'
    return
}

if (Get-Process -Name StackEpoch -ErrorAction SilentlyContinue) { throw 'Close StackEpoch before a fresh install.' }
if (Test-Path -LiteralPath $core -PathType Leaf) {
    $version = [Reflection.AssemblyName]::GetAssemblyName($core).Version
    if ($version.Major -ne 5 -or $version.Minor -ne 4 -or $version.Build -lt 23 -or
        -not (Test-Path -LiteralPath (Join-Path $loaderDir 'core\0Harmony.dll') -PathType Leaf) -or
        -not (Test-Path -LiteralPath $doorstopDll -PathType Leaf) -or
        -not (Test-Path -LiteralPath $doorstopIni -PathType Leaf)) {
        throw 'An existing loader was found, but it is not the supported BepInEx 5.4.23.x Windows setup. Nothing was overwritten.'
    }
    Write-Output "Reusing BepInEx $version."
} else {
    # Do not replace another loader, even if it only has a partial install.
    foreach ($name in @('BepInEx','winhttp.dll','doorstop_config.ini','.doorstop_version','version.dll','dxgi.dll','dinput8.dll')) {
        if (Test-Path -LiteralPath (Join-Path $game $name)) { throw "Existing loader/proxy path '$name'. Nothing was overwritten." }
    }
    $staging = Join-Path ([IO.Path]::GetTempPath()) ('StackEpochTrainer-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $staging | Out-Null
    $archive = Join-Path $staging 'BepInEx.zip'
    try {
        $cache = Join-Path $PSScriptRoot '.tools\bepinex.zip'
        if (Test-Path -LiteralPath $cache -PathType Leaf) {
            Copy-Item -LiteralPath $cache -Destination $archive
        } else {
            Invoke-WebRequest -Uri $loaderUrl -OutFile $archive -UseBasicParsing
        }
        if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $loaderHash) { throw 'BepInEx download checksum did not match.' }
        $expanded = Join-Path $staging 'verified'
        Expand-Archive -LiteralPath $archive -DestinationPath $expanded
        $created = [Collections.Generic.List[string]]::new()
        try {
            foreach ($folder in @($loaderDir, (Join-Path $loaderDir 'core'))) {
                New-Item -ItemType Directory -Path $folder | Out-Null
                $created.Add($folder)
            }
            foreach ($file in (Get-ChildItem -LiteralPath (Join-Path $expanded 'BepInEx\core') -File)) {
                $path = Join-Path (Join-Path $loaderDir 'core') $file.Name
                [IO.File]::Copy($file.FullName, $path)
                $created.Add($path)
            }
            foreach ($name in @('doorstop_config.ini','.doorstop_version','winhttp.dll')) {
                $path = Join-Path $game $name
                [IO.File]::Copy((Join-Path $expanded $name), $path)
                $created.Add($path)
            }
        } catch {
            # Reverse creation order. Directory removals are nonrecursive and only if empty.
            $created.Reverse()
            foreach ($path in $created) {
                if ([IO.File]::Exists($path)) { [IO.File]::Delete($path) }
                elseif ([IO.Directory]::Exists($path) -and -not [IO.Directory]::EnumerateFileSystemEntries($path).GetEnumerator().MoveNext()) { [IO.Directory]::Delete($path) }
            }
            throw
        }
    } finally {
        # The staging name is generated by this invocation; constrain cleanup to the resolved temp directory.
        $resolvedStaging = (Resolve-Path -LiteralPath $staging).ProviderPath
        $resolvedTemp = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).ProviderPath.TrimEnd('\')
        if ([IO.Path]::GetDirectoryName($resolvedStaging) -eq $resolvedTemp -and
            [IO.Path]::GetFileName($resolvedStaging) -match '^StackEpochTrainer-[0-9a-f]{32}$') {
            Remove-Item -LiteralPath $resolvedStaging -Recurse -Force
        }
    }
}
New-Item -ItemType Directory -Force -Path $pluginDir | Out-Null
[IO.File]::Copy($plugin, $dest)
Write-Output "Installed: $dest"
Write-Output 'Launch through Steam and click Trainer in the upper-right corner.'

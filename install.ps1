# Builds and tests, then copies the mod to the game's local mods folder. Close the game first.
# -WithDiagnostics adds the mod that measures how the game renders when Ctrl + Shift + D is pressed. The next install without it takes it away.
param([switch]$WithDiagnostics)
$ErrorActionPreference = 'Stop'
if (Get-Process Cities -ErrorAction SilentlyContinue) { throw 'Close Cities: Skylines first.' }
& "$PSScriptRoot\build.ps1"
& powershell -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\test.ps1"
if ($LASTEXITCODE -ne 0) { throw 'The tests failed. Nothing was installed.' }
# The tests take a while, and the game may have been started since. It loads a mod again when its file changes.
if (Get-Process Cities -ErrorAction SilentlyContinue) { throw 'Close Cities: Skylines first. Nothing was installed.' }
# See Copy in src\Visuals\Mod.cs.
$shared = 'C:\Program Files (x86)\Steam\steamapps\workshop\content\255710\3863201176\CS1_Visuals.dll'
if ((Test-Path $shared) -and [Reflection.AssemblyName]::GetAssemblyName($shared).Version -eq [Reflection.AssemblyName]::GetAssemblyName("$PSScriptRoot\bin\CS1_Visuals\CS1_Visuals.dll").Version) {
    throw 'The copy from the Workshop has the same version, so the game would leave this one out. Nothing was installed.'
}
$mods = Join-Path $env:LOCALAPPDATA 'Colossal Order\Cities_Skylines\Addons\Mods'
$files = @('CS1_Visuals\CS1_Visuals.dll')
$probe = 'CS1_Visuals_Diagnostics\CS1_Visuals.Diagnostics.dll'
if ($WithDiagnostics) { $files += $probe }
elseif (Test-Path "$mods\$probe") {
    Remove-Item "$mods\$probe"
    $left = Split-Path "$mods\$probe"
    if (-not (Get-ChildItem $left -Force)) { Remove-Item $left }
    Write-Output "REMOVED $probe"
}
foreach ($file in $files) {
    $source = Join-Path "$PSScriptRoot\bin" $file
    $target = Join-Path $mods $file
    New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
    Copy-Item $source $target -Force
    if ((Get-FileHash $source).Hash -ne (Get-FileHash $target).Hash) { throw "$target differs from the build." }
    Write-Output "INSTALLED $target"
}
foreach ($folder in 'LUTs', 'Looks', 'Ground') {
    $target = "$mods\CS1_Visuals\$folder"
    if (Test-Path $target) { Remove-Item $target -Recurse -Force }
    Copy-Item "$PSScriptRoot\assets\$folder" $target -Recurse
    Write-Output "INSTALLED $((Get-ChildItem $target).Count) files in $folder"
}
$bundle = "$PSScriptRoot\assets\cs1_visuals"
if (Test-Path $bundle) { Copy-Item $bundle "$mods\CS1_Visuals\cs1_visuals" -Force; Write-Output 'INSTALLED shaders' }
else { Write-Output 'No shader file yet. Corner shading and sharpness stay hidden.' }

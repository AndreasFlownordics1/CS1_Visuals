# Builds both mods with the .NET 3.5 compiler in Windows, against the game's own assemblies.
# -ToShare builds only Visuals, with the version for the Workshop, in bin\share\Content. Use workshop.ps1 in CS1_Workshop for all that goes there.
param([string]$Game = 'C:\Program Files (x86)\Steam\steamapps\common\Cities_Skylines', [string]$Workshop = 'C:\Program Files (x86)\Steam\steamapps\workshop\content\255710', [switch]$ToShare)
$ErrorActionPreference = 'Stop'
$managed = Join-Path $Game 'Cities_Data\Managed'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v3.5\csc.exe'
$refs = 'mscorlib', 'System', 'System.Core', 'System.Xml', 'UnityEngine', 'ICities', 'ColossalManaged', 'Assembly-CSharp', 'Assembly-CSharp-firstpass' |
    ForEach-Object { "/reference:$managed\$_.dll" }
$harmony = "/reference:$Workshop\2040656402\CitiesHarmony.Harmony.dll"
if (-not (Test-Path "$Workshop\2040656402\CitiesHarmony.Harmony.dll")) { throw 'Harmony is missing. Subscribe to Harmony on the Workshop first.' }
$mods = @(@('Visuals', 'CS1_Visuals', 'CS1_Visuals.dll', $harmony), @('Diagnostics', 'CS1_Visuals_Diagnostics', 'CS1_Visuals.Diagnostics.dll', $null))
if ($ToShare) { $mods = @(, @('Visuals', 'share\Content', 'CS1_Visuals.dll', $harmony)); $refs = @($refs) + '/define:WORKSHOP' }
foreach ($mod in $mods) {
    # The source code on the Workshop has only the first.
    if (-not (Test-Path "$PSScriptRoot\src\$($mod[0])")) { continue }
    $out = Join-Path $PSScriptRoot "bin\$($mod[1])"
    New-Item -ItemType Directory -Force $out | Out-Null
    $more = @($refs)
    if ($mod[3]) { $more += $mod[3] }
    & $csc /nologo /noconfig /nostdlib /target:library /optimize+ /warn:4 $more "/out:$out\$($mod[2])" "$PSScriptRoot\src\$($mod[0])\*.cs"
    if ($LASTEXITCODE -ne 0) { throw "Build of $($mod[1]) failed with exit code $LASTEXITCODE" }
    Get-Item "$out\$($mod[2])" | Select-Object Name, Length
}

# Runs the checks that need no game.
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v3.5\csc.exe'
New-Item -ItemType Directory -Force "$PSScriptRoot\bin" | Out-Null
$s = "$PSScriptRoot\src\Visuals"
& $csc /nologo /optimize+ /warn:4 "/out:$PSScriptRoot\bin\Tests.exe" "$s\Grading.cs" "$s\Air.cs" "$s\Shade.cs" "$s\WaterTone.cs" "$s\Params.cs" "$s\Looks.cs" "$s\LutPack.cs" "$s\Settings.cs" "$s\Guard.cs" "$s\Cascades.cs" "$s\ShadowDistance.cs" "$s\Tiles.cs" "$s\Parts.cs" "$s\Soil.cs" "$s\Themes.cs" "$s\Mixes.cs" "$s\FolderWatch.cs" "$s\GroundPicture.cs" "$s\SkyFiles.cs" "$s\RoadEdges.cs" "$s\AdditiveProfile.cs" "$s\Text.cs" "$PSScriptRoot\tests\TestPackage.cs" "$PSScriptRoot\tests\Tests.cs"
if ($LASTEXITCODE -ne 0) { throw 'The tests did not build.' }
& "$PSScriptRoot\bin\Tests.exe" "$PSScriptRoot\assets"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
# How far away things are drawn, with small stand-ins for Unity and the game.
& $csc /nologo /optimize+ /warn:4 "/out:$PSScriptRoot\bin\DistanceTests.exe" "$s\Distances.cs" "$s\GlassLod.cs" "$s\LostEffects.cs" "$s\CityPace.cs" "$s\Additive.cs" "$s\AdditiveProfile.cs" "$s\Params.cs" "$s\Looks.cs" "$s\LutPack.cs" "$s\Settings.cs" "$s\Parts.cs" "$s\Soil.cs" "$s\Text.cs" "$PSScriptRoot\tests\distances\Game.cs" "$PSScriptRoot\tests\distances\DistanceTests.cs"
if ($LASTEXITCODE -ne 0) { throw 'The test of the distances did not build.' }
& "$PSScriptRoot\bin\DistanceTests.exe"
exit $LASTEXITCODE

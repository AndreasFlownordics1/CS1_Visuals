# -Run ShadowTest measures the shadow settings instead, -Run MistTest checks the haze texture, and -Run LutTest
# reads the mod's LUTs with the built mod and the game's own table code. -Run LightTest measures the light on walls in the shade.
# -Run PlumeTest checks light and haze on smoke, and -Run TreeTest the pictures of distant trees. -Run SoftTest measures soft shadows,
# -Run SmoothTest smooth edges, -Run DetailTest the detail in textures and how much to sharpen, -Run GroundTest the painted ground and map themes, and
# -Run ReflectionTest what water and windows mirror, -Run SkyTest pictures of skies, -Run WaterTest the water's own colors, waves and foam, and
# -Run LineTest that the lines around districts stay off the sky, -Run ToolTest that the lines of tools leave no trail, and -Run RoadTest that roads get new maps of the land only when it has changed.
# Runs src/Visuals/Effects.cs with the built shader file on a small scene in the Unity 5.6.7 editor. Pictures land in bin\unity-test.
param([string]$Run = 'EffectsTest', [string]$Unity = 'C:\Program Files\Unity\Editor\Unity.exe')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..\..").Path
# These three compare hundreds of large pictures, and the editor keeps them all until it ends.
$needs = @{ SmoothTest = 27; DetailTest = 14; SoftTest = 12; SkyTest = 6 }[$Run]
& "$root\tests\room.ps1" -Needs $(if ($needs) { $needs } else { 3 })
$project = "$root\bin\unity-test"
New-Item -ItemType Directory -Force "$project\Assets\Editor", "$project\Assets\Mod", "$project\Bundle" | Out-Null
Copy-Item "$root\assets\cs1_visuals" "$project\Bundle" -Force
# Unity skips image effects outside play mode unless the component asks for them. Everything else is the real file.
# Sorting the stand-ins into the same folder keeps them in the same assembly.
# Outside play mode Unity also only removes things at once.
foreach ($pair in @(@('Effects', 'FinishOnCamera'), @('Atlas', 'AtlasCamera'), @('DistantTrees', 'DistantTrees'), @('TreeShade', 'TreeShade'), @('Smoothing', 'Smoothing'), @('GroundPaint', 'GroundPaint'), @('Ground', 'Ground'), @('Reflections', 'Reflections'), @('Water', 'Water'), @('Skies', 'Skies'), @('DistrictLines', 'DistrictLines'), @('RoadMaps', 'RoadMaps'))) {
    $code = Get-Content "$root\src\Visuals\$($pair[0]).cs" -Raw
    foreach ($name in 'AtlasCamera', 'FinishOnCamera') { $code = $code.Replace("public class $name", "[ExecuteInEditMode] public class $name") }
    $code = $code.Replace('Object.Destroy(', 'Object.DestroyImmediate(')
    Set-Content "$project\Assets\Mod\$($pair[1]).cs" $code -Encoding UTF8
}
$test = Get-Content "$PSScriptRoot\EffectsTest.cs" -Raw
$test = $test.Replace('using UnityEditor;', "#if UNITY_EDITOR`r`nusing UnityEditor;`r`n#endif")
Set-Content "$project\Assets\Mod\EffectsTest.cs" $test -Encoding UTF8
Copy-Item "$root\src\Visuals\HiddenEffect.cs", "$root\src\Visuals\TextureDetail.cs", "$root\src\Visuals\SoftShadows.cs", "$root\src\Visuals\Cascades.cs", "$root\src\Visuals\ShadowDistance.cs", "$root\src\Visuals\Air.cs", "$root\src\Visuals\Mist.cs", "$root\src\Visuals\Shade.cs", "$root\src\Visuals\Grading.cs", "$root\src\Visuals\Plumes.cs", "$PSScriptRoot\PlumeTest.cs", "$PSScriptRoot\ShadowTest.cs", "$PSScriptRoot\SoftTest.cs", "$PSScriptRoot\SmoothTest.cs", "$PSScriptRoot\MistTest.cs", "$PSScriptRoot\LutTest.cs", "$PSScriptRoot\LightTest.cs", "$PSScriptRoot\TreeTest.cs", "$PSScriptRoot\TreeGame.cs", "$PSScriptRoot\GroundTest.cs", "$PSScriptRoot\ReflectionTest.cs", "$PSScriptRoot\WaterTest.cs", "$PSScriptRoot\LineTest.cs", "$PSScriptRoot\ToolTest.cs", "$PSScriptRoot\RoadTest.cs", "$PSScriptRoot\RoadGame.cs", "$root\src\Visuals\RoadEdges.cs", "$root\src\Visuals\WaterTone.cs", "$root\src\Visuals\Tiles.cs", "$root\src\Visuals\Job.cs", "$root\src\Visuals\Parts.cs", "$root\src\Visuals\Soil.cs", "$root\src\Visuals\Themes.cs", "$root\src\Visuals\Mixes.cs", "$root\src\Visuals\Params.cs", "$root\src\Visuals\GroundPicture.cs", "$root\src\Visuals\SkyFiles.cs", "$root\src\Visuals\SkyNow.cs", "$root\src\Visuals\Text.cs", "$PSScriptRoot\SkyTest.cs", "$root\tests\TestPackage.cs" "$project\Assets\Mod" -Force
Copy-Item "$PSScriptRoot\Sum.shader", "$PSScriptRoot\Wire.shader", "$root\shaders\Core.cginc", "$root\shaders\Air.cginc" "$project\Assets" -Force
Remove-Item "$project\test.txt", "$project\Assets\Mod\Haze.cs*", "$project\Assets\Mod\SharpenOnCamera.cs*" -ErrorAction SilentlyContinue
$process = Start-Process $Unity -ArgumentList "-batchmode -projectPath `"$project`" -executeMethod CS1Visuals.$Run.Run -logFile `"$project\test.log`"" -PassThru
if (-not $process.WaitForExit(240000)) { $process.Kill(); throw 'Unity took too long and was stopped.' }
Select-String -Path "$project\test.log" -Pattern 'error CS|\[test\]' | ForEach-Object { $_.Line } | Select-Object -Unique
if (-not (Test-Path "$project\test.txt")) { throw "No result. See $project\test.log" }
$result = Get-Content "$project\test.txt"
$result
if ($process.ExitCode -ne 0 -or $result -match '^(FAILED|EXCEPTION|NO SHADER|loaded False)') { throw "$Run failed. See $project\test.log" }

# Shows the real panel with the game's own interface code in the Unity 5.6.7 editor, clicks through it with a mouse of its own and
# saves pictures in bin\panel-test-<height>\Out. Each screen height has its own project, so they run at the same time.
# -City takes a picture of a city to put behind the panel, and -Workshop a folder with real map themes in place of made-up ones.
param([string]$Heights = '2160 1080', [string]$City, [string]$Workshop, [string]$Unity = 'C:\Program Files\Unity\Editor\Unity.exe', [string]$Game = 'C:\Program Files (x86)\Steam\steamapps\common\Cities_Skylines')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..\..").Path
& "$root\tests\room.ps1" -Needs (2 * ($Heights -split ' ').Count)
if (-not $City) { $City = "$root\assets\Looks\Game.jpg" }
$runs = foreach ($height in $Heights -split ' ') {
    $project = "$root\bin\panel-test-$height"
    New-Item -ItemType Directory -Force "$project\Assets\Mod", "$project\Assets\Plugins\x86_64", "$project\Assets\Fonts", "$project\Out" | Out-Null
    if (-not (Test-Path "$project\Assets\Fonts\OpenSans.ttf")) {
        python "$PSScriptRoot\fonts.py" $Game "$project\Assets\Fonts"
        if ($LASTEXITCODE -ne 0) { throw 'The game''s fonts were not found.' }
    }
    foreach ($file in 'ColossalManaged', 'ICSharpCode.SharpZipLib') { Copy-Item "$Game\Cities_Data\Managed\$file.dll" "$project\Assets\Plugins" -Force }
    # The game reads pictures with this one.
    Copy-Item "$Game\Cities_Data\Plugins\ColossalNative.dll" "$project\Assets\Plugins\x86_64" -Force
    foreach ($file in 'Panel', 'PanelList', 'PanelThemes', 'PanelSkies', 'PanelView', 'UiKit', 'Pictures', 'Text', 'Looks', 'LutPack', 'Params', 'Settings', 'Parts', 'Soil', 'Themes', 'Mixes', 'FolderWatch', 'ThemePictures', 'Ground', 'GroundPaint', 'GroundPicture', 'Skies', 'SkyFiles', 'SkyCards', 'SkyNow', 'Reflections', 'Job') { Copy-Item "$root\src\Visuals\$file.cs" "$project\Assets\Mod" -Force }
    Copy-Item "$PSScriptRoot\*.cs", "$PSScriptRoot\*.shader" "$project\Assets\Mod" -Force
    Copy-Item "$root\tests\TestPackage.cs" "$project\Assets\Mod" -Force
    Copy-Item $City "$project\city.jpg" -Force
    Copy-Item "$root\assets\cs1_visuals" "$project\cs1_visuals" -Force
    Set-Content "$project\workshop.txt" $Workshop
    Set-Content "$project\height.txt" $height
    Remove-Item "$project\test.txt", "$project\Out\*.png" -ErrorAction SilentlyContinue
    $process = Start-Process $Unity -ArgumentList "-batchmode -projectPath `"$project`" -executeMethod CS1Visuals.PanelTest.Run -logFile `"$project\test.log`"" -PassThru
    [pscustomobject]@{ Height = $height; Project = $project; Process = $process }
}
$bad = 0
foreach ($run in $runs) {
    if (-not $run.Process.WaitForExit(240000)) { $run.Process.Kill(); Write-Output "$($run.Height): Unity took too long and was stopped."; $bad++; continue }
    # Unity can also end before it writes a log.
    Select-String -Path "$($run.Project)\test.log" -Pattern 'error CS' -ErrorAction SilentlyContinue | ForEach-Object { $_.Line } | Select-Object -Unique
    if (-not (Test-Path "$($run.Project)\test.txt")) { Write-Output "$($run.Height): no result, see $($run.Project)\test.log"; $bad++; continue }
    Get-Content "$($run.Project)\test.txt" | ForEach-Object { "$($run.Height): $_" }
    if ($run.Process.ExitCode -ne 0) { $bad++ }
}
exit $bad

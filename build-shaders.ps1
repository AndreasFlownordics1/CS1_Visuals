# Builds the shader file with the Unity 5.6.7 editor. Only needed when something in shaders\ changes.
param([string]$Unity = 'C:\Program Files\Unity\Editor\Unity.exe')
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Unity)) { throw "Unity 5.6.7f1 was not found at $Unity. Pass its place with -Unity." }
$version = (Get-Item $Unity).VersionInfo.ProductVersion
if ($version -notlike '5.6.7*') { throw "This is Unity $version. The game needs 5.6.7f1." }
if (Test-Path "$PSScriptRoot\tests\room.ps1") { & "$PSScriptRoot\tests\room.ps1" }
$project = Join-Path $PSScriptRoot 'bin\unity'
New-Item -ItemType Directory -Force "$project\Assets\Editor", "$project\Out", "$PSScriptRoot\assets" | Out-Null
Copy-Item "$PSScriptRoot\shaders\*.shader", "$PSScriptRoot\shaders\*.cginc" "$project\Assets" -Force
Copy-Item "$PSScriptRoot\shaders\BuildBundle.cs" "$project\Assets\Editor" -Force
$run = Start-Process $Unity -ArgumentList "-batchmode -projectPath `"$project`" -executeMethod BuildBundle.Run -logFile `"$project\build.log`"" -Wait -PassThru
Select-String -Path "$project\build.log" -Pattern 'Shader error|Shader warning|error CS|Shader failed' | ForEach-Object { $_.Line }
if ($run.ExitCode -ne 0) { throw "Unity stopped with code $($run.ExitCode). See $project\build.log" }
Copy-Item "$project\Out\cs1_visuals" "$PSScriptRoot\assets\cs1_visuals" -Force
Get-Item "$PSScriptRoot\assets\cs1_visuals" | Select-Object Name, Length

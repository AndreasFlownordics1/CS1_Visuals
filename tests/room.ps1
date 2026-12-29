# Stops a script before Unity takes memory that the game needs. A city with many assets can take nearly all that Windows has to give.
# On 23 December 2026 three tests started beside such a city, and Windows closed the game with all that was not saved.
# -Needs is the most memory all editors of the script take together, in GB. 8 more are kept free for everything else on the PC.
param([double]$Needs = 3, [string]$Game = 'Cities')
$ErrorActionPreference = 'Stop'
if (Get-Process $Game -ErrorAction SilentlyContinue) { throw 'Close Cities: Skylines first. Unity beside it can take the last memory, and then the city is lost.' }
$left = (Get-CimInstance Win32_OperatingSystem).FreeVirtualMemory / 1MB
if ($left -lt $Needs + 8) { throw ('Windows has {0:0} GB of memory left to give, and this needs {1:0}. Close something first.' -f $left, ($Needs + 8)) }

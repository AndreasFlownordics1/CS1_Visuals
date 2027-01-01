# CS1_Visuals

A mod for Cities: Skylines 1 that improves the picture and has one panel for all of it: light, shadows, colors, ground, sky, water, weather and draw distances.

[Get it on the Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3863201176)

![A landscape with the mod](workshop/01-city.jpg)

## What is here

| Folder | What it holds |
| --- | --- |
| `src/Visuals` | The mod, in C# 3. Good places to start are `Controller.cs`, which connects the panel to the picture, `Params.cs`, the table of all sliders, and `GameState.cs`, which writes to the game's picture and puts its own values back |
| `shaders` | The shaders, for Unity 5.6 |
| `luts` | The scripts that make the LUTs |
| `assets` | The LUTs, the pictures in the panel and the built shader file |
| `tests` | The tests. Those in `tests/panel` and `tests/shaders` need the Unity 5.6.7f1 editor |
| `src/Diagnostics` | A small mod of its own that measures how the game draws. It is only for development |
| `workshop` | What belongs to the Workshop page. `WORKSHOP.txt` has the text of the page |

The ground textures are not here. They are made from textures by theme creators who gave them for this mod, and they come with the mod on the Workshop.

## Build it

You need the game, the C# compiler from .NET Framework 3.5, and a subscription to Harmony on the Workshop.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

If the game is not in `C:\Program Files (x86)\Steam`, add `-Game` with the path to the folder `Cities_Skylines` and `-Workshop` with the path to `workshop\content\255710`.

To use your own build, close the game. Copy the mod's folder from the Workshop to `%LOCALAPPDATA%\Colossal Order\Cities_Skylines\Addons\Mods\CS1_Visuals` and put your `bin\CS1_Visuals\CS1_Visuals.dll` in it. Then turn the copy from the Workshop off in Content Manager.

`test.ps1` runs the checks that need no game. Copy the folder `Ground` from the mod on the Workshop to `assets` first. `build-shaders.ps1` builds the shader file, and is only needed when a shader changes.

## How it was made

Most of the code was written with AI (Claude).

The additive shader lights and the distances of glass models are based on [Visibility Control](https://github.com/algernon-A/VisibilityControl) by algernon and others, under the MIT license. See [THIRD-PARTY.txt](THIRD-PARTY.txt).

Many of the ideas come from older mods: Render It!, Play It! and Toggle It! by Keallu, Lumina and Theme Mixer 2.5 by Nyoko, Theme Mixer 2 by TPB, AD Cloud Replacer by neinnew, ROTTERdam by xlf1024 and Visibility Control by algernon.

If something here needs credit and does not have it, please open an issue.

Skate Story Mod loader
======================

This repository is the first working mod loader for the game [Skate Story](https://store.steampowered.com/app/1263240/Skate_Story/).

It is also my first Unity mod and my first foray into .NET, so set your expectations accordingly.

Outline:

* `SkateStory_BepInEx.Preload` defines a [BepInEx 5 preloader patcher](https://docs.bepinex.dev/v5.4.21/articles/dev_guide/preloader_patchers.html) to fix compatibilty between the *stripped* libraries (Rewired + Animatic) and the *unstripped* system assemblies necessary for BepInEx to run.
* `SkateStory_BepInEx.Runtime` defines a simple (mostly example) BepInEx mod. Current features:
  * Enables built-in debug menu (nothing too useful in there)
  * Unlocks the Photo Mode camera so it can move anywhere on the map

Building
--------

Requirements:

* A Linux (or WSL2 I suppose?) environment, because that's what I use
* [Unity 6000.45f1](https://unity.com/releases/editor/whats-new/6000.0.45f1) installed somewhere
* Skate Story

Then just run `./build.sh <Path to Skate Story> <Path to Unity-6000.45f1>`.  
This will generate a `./SkateStory-BepInEx-*.zip` file containing all the necessary files to mod the game.

Installing
----------

1. Download the latest release (or build it yourself)
2. Extract all files in your game directory such that `winhttp.dll` is next to`SkateStory.exe`.

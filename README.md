# Modpacks

A [Raft](https://store.steampowered.com/app/648800/Raft/) mod for bundling your mods into modpacks, sharing them with friends and choosing which mods each world uses.

> **Status: version 2 is a full rewrite and still in testing.** The last release is 1.3, available on [RaftModding](https://www.raftmodding.com/mods/modpacks).

## Features

### Modpacks

- Create, edit, rename, copy and delete modpacks on the **Modpacks** page of the Raft Mod Loader menu
- Add and remove any installed mod
- Save each modpack as a single `.rmod` file that shows up in the mod list right away
- Open modpacks made with version 1.3. Edit and save one to convert it.

**Loading a modpack**

1. Finds the mods in the modpack that aren't installed.
2. Lists them and installs them once you agree.
3. Loads every mod in the modpack.

**Unloading a modpack** unloads the mods it loaded. Mods that were already running, or that another loaded modpack needs, stay loaded.

**Permanent mods** can't be switched while Raft is running. If a modpack brings new ones, a box asks you to restart, and its button restarts Raft together with the mod loader and then finishes loading the modpack.

Otherwise, modpacks don't load by themselves when Raft starts. Their permanent mods do, because the mod loader starts those together with Raft. To turn them off again, unload the modpack. If it isn't loaded, load it first.

### Sharing

For each modpack, choose how your friends get the mods:

- **Download:** the file only holds the list of mods and their versions. Missing mods are downloaded from RaftModding.
- **Included:** the mods are inside the file, so it also works offline and with mods that aren't on RaftModding.

### Mod settings

A modpack can also bring the settings of its mods, if they use [Extra Settings API](https://www.raftmodding.com/mods/extra-settings-api).

1. Load the mods and set them up in the main menu.
2. Tick **Include the current settings of the mods** in the modpack and save it. It's off by default.

- Texts you typed into settings are shown before they are saved, so nothing private gets shared by accident. You can leave them out.
- Friends see which settings would change and decide whether to use them. They are only asked again if the modpack's settings change.
- **Undo settings** brings their own settings back.
- Keybinds, passwords and settings that only exist inside a world aren't shared.

### Public modpacks

- Browse and install public modpacks from the [official Google Drive folder](https://drive.google.com/drive/folders/19aloPijaclMGJ4FFohayoYWA2U9TW6Ah)
- The collection is curated: only FranzFischer78 adds modpacks to it

### World profiles

- Choose the mods for each world with a **Select mods** button on Raft's own New Game and Load Game screens
- Use a modpack or pick individual mods
- The right mods are loaded and unloaded when you create or load the world. Permanent mods stay on unless you untick them.
- A warning before you load a world without mods it used last time
- The same restart box when a profile change involves permanent mods

### Joining servers

- See which mods you're missing when a server requires them
- Download the exact versions from RaftModding after you confirm, then join again with one click

### Interface

- Everything is in the Raft Mod Loader menu and Raft's own menus, with no extra hotkeys
- The same look as those menus: same colors, font, buttons and textures
- Progress and readable error messages for installing and loading

## Limits

- Modpacks and world profiles are changed from the main menu, not during a game.
- Switching permanent mods needs a restart of Raft.
- Only mods published on RaftModding can be downloaded automatically.
- Settings can only be shared for mods that use Extra Settings API and list their settings in their `modinfo.json`.
- Friends need version 2 of this mod to use a modpack made with it.

## Building from source

You need Windows, Visual Studio with the .NET Framework 4.8 developer tools, Raft and [Raft Mod Loader](https://www.raftmodding.com/loader).

1. Clone the repository into a folder named `RaftModpackCreatorNew`. The build script relies on that name.
2. Open `RaftModpackCreatorNew.sln`.
3. If references are missing, point them to your own folders:
   - Raft: `Raft_Data\Managed` in the game folder
   - Raft Mod Loader: `%AppData%\RaftModLoader`
   - After a Raft update, start Raft once with the loader. It refreshes the copy of Raft's code that the project builds against.
4. Build the solution. This creates `RaftModpackCreatorNew.rmod` in the repository folder.

| Folder | What's in it |
| --- | --- |
| `Core` | The modpack file format and saved settings |
| `Mods` | Installing, loading and unloading mods, and their settings |
| `Online` | RaftModding and the public modpacks |
| `World` | World profiles, joining servers and the changes to Raft's menus |
| `UI` | The code behind the interface |
| `ModpackTemplate` | Files that are put into every modpack |

### User interface

The interface uses Unity's UI Toolkit, styled with USS. It lives in its own Unity project, `ModpacksUI`:

1. Open `ModpacksUI` with Unity 2021.3, the same release line Raft uses.
2. Edit the layouts and styles in `Assets/UI`.
3. Choose **Modpacks > Build UI Bundle**. This writes `modpacks_ui.assets` into the mod's `Assets` folder.
4. Build the mod as described above.

Raft's font and textures aren't part of this repository. The mod takes them from the running game.

### Banners and icons

The banners and icons of the mod and of new modpacks are web pages in `Banner`. After changing one, run `Banner/render.ps1` to create the images again. This needs Microsoft Edge.

## License

Copyright © 2022-2027 FranzFischer78. All rights reserved. See [LICENSE](LICENSE).

## Credits

- Mod by [FranzFischer78](https://github.com/FranzFischer78)
- `build.bat` by TeKGameR

# Raft Modpack Creator

A [Raft](https://store.steampowered.com/app/648800/Raft/) mod for creating and editing modpacks from inside the game. A modpack is a single `.rmod` file that loads a whole list of mods at once, so you can share a setup with friends or switch between setups of your own.

On RaftModding, the mod is listed as **[Modpacks](https://www.raftmodding.com/mods/modpacks)**. Current version: 1.3.

## Features

- Adds a **Manage Modpacks** page to the Raft Mod Loader menu
- Builds modpacks from the mods you have installed
- Opens existing modpacks for editing
- Saves each modpack as a normal `.rmod` file in your `mods` folder

## Installation

1. Install [Raft Mod Loader](https://www.raftmodding.com/loader).
2. Download the mod from its [RaftModding page](https://www.raftmodding.com/mods/modpacks).
3. Put the `.rmod` file in the `mods` folder inside your Raft game folder.
4. Start Raft through the mod loader and load **Modpacks**.

## Usage

### Create a modpack

1. In the mod loader menu, open **Manage Modpacks**.
2. Create a new modpack and give it a name.
3. Click the installed mods you want to add.
4. Save. The file appears in your `mods` folder, with spaces in the name replaced by dashes (`My Pack` becomes `My-Pack.rmod`).

### Edit a modpack

Choose it from the dropdown on the same page, make your changes and save.

### Share a modpack

Send your friends the modpack's `.rmod` file. It holds the list of mods, **not the mods themselves**, so everyone also needs those mods installed. Loading the modpack then loads every mod on the list.

## Known limitations

- Removing a mod from a modpack may only remove it from the on-screen list, so it can still be there after saving. If that happens, create a new modpack without it.
- Mod profiles (a separate set of mods for each world) are disabled because some mods don't unload cleanly.
- **Browse Modpacks** is a placeholder and doesn't do anything yet.

## Building from source

You need Windows, Visual Studio with the .NET Framework 4.8 developer tools, Raft and Raft Mod Loader.

1. Open `RaftModpackCreatorNew.sln`.
2. If references are missing, point them to your own folders:
   - Raft: `Raft_Data\Managed` in the game folder
   - Raft Mod Loader: `%AppData%\RaftModLoader\binaries`
3. Build the solution. The post-build step runs `build.bat`, which packs the mod into `RaftModpackCreatorNew.rmod` in the repository's root folder.

`build.bat` uses the name of the repository folder, so clone it into a folder named `RaftModpackCreatorNew`.

## License

Copyright © 2022-2023 FranzFischer78. All rights reserved. See [LICENSE](LICENSE).

## Credits

- Mod by [FranzFischer78](https://github.com/FranzFischer78)
- `build.bat` by TeKGameR

# TerrariaWeb

Play your own copy of Terraria in a browser tab: https://starswithpatterns.github.io/TerrariaWeb/

This is a loader, not a remake. It contains no Terraria code, art or sound. You choose the folder of
the Windows version you own, the page copies it into this browser's private storage, and the game
runs from there. Your files are not uploaded anywhere.

## Playing

1. Open the page in Chrome or Edge on a computer.
2. Choose your Terraria folder, usually `C:\Program Files (x86)\Steam\steamapps\common\Terraria`.
3. Press Play.

You choose the folder once; the files stay in the browser for next time. Characters and worlds are
saved there every minute while you play, and when you switch tabs or use Save & Exit. The **Saves**
tab lists them. Clearing the browser's site data deletes them, so use **Download backup**. **Add saves** takes `.plr` and `.wld` files or a backup zip. On Windows your existing ones are in
`Documents\My Games\Terraria`.

## What does not work

- Multiplayer. A web page cannot open the network connections the game uses.
- Steam features: achievements on Steam, cloud saves, Workshop.
- Mods and tModLoader.
- Phones and tablets are untested, and unlikely to have enough memory.

Tested with Terraria 1.4.6.2 for Windows, from Steam. Other versions may fail to start.

## How it works

- `web/` is the page. A service worker adds the isolation headers that threads need, because GitHub
  Pages cannot send them. The import packs the 16,000 asset files into one archive, which is much
  faster to read.
- `src/Patcher` edits the game's program in memory, in the browser, each time it starts. It swaps
  Microsoft's XNA for [FNA](https://github.com/FNA-XNA/FNA) and removes calls into Windows.
- `src/Shims` stands in for the Windows features that are gone.
- `src/Loader` is the .NET WebAssembly program that ties it together. Open-source libraries are
  compiled ahead of time; the game itself is interpreted and compiled in pieces as it runs.

## Building

Needs git, curl and Node 20 or newer, in Git Bash on Windows or a Linux shell. It has only been run on
Windows.

```
bash tools/setup.sh
bash tools/build.sh
node tools/serve.mjs 8080
bash tools/deploy.sh
```

`setup.sh` downloads about 3 GB of tools into `.tools/`. `serve.mjs` serves the site at
http://127.0.0.1:8080/TerrariaWeb/. `deploy.sh` publishes it to the `gh-pages` branch.

`src/Check` runs the patcher against a real copy on the desktop and lists anything unresolved, which
is the first thing to try after a game update:

```
.tools/dotnet/dotnet run -c Release --project src/Check -- "<Terraria folder>"
```

## Credits

[FNA](https://github.com/FNA-XNA/FNA), [SDL](https://libsdl.org), [Mono.Cecil](https://github.com/jbevain/cecil)
and .NET do the heavy lifting. The native libraries come from
[r58Playz/FNA-WASM-Build](https://github.com/r58Playz/FNA-WASM-Build), and
[terraria-wasm](https://github.com/MercuryWorkshop/terraria-wasm) showed that this was possible.
Licences are in [web/licenses.txt](web/licenses.txt).

Unofficial, and not affiliated with Re-Logic. Terraria is a trademark of Re-Logic.

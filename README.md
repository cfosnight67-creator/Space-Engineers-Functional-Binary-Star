# True Binary Star (Space Engineers 1 plugin)

Adds a second star with its own light and shadows. Requires Pulsar and the Real Stars mod.

**Early test version.** Lighting, shadows and chat settings work on game version 1.211.018. Other setups are untested.

Logs and settings are in `%APPDATA%\Pulsar\Legacy\Local\TrueBinaryStarPlugin`. The plugin writes `LightDir.TrueBinaryStar.hlsl` and `Star2.hlsli` into the game's `Content\Shaders\Lighting` folder; the original files are not changed.

To build: `dotnet build -c Release -p:Bin64="<your Space Engineers Bin64 folder>"`

## Recommended specs
1. Minimum: RX580 8GB at 4096 texture resolution
2. Recommended: RTX 2060 Super at 8192 texture resolution (estimated, not tested)

8192 looks much better, but is much more demanding.

On weaker hardware, run `/star2 res 2048` or `/star2 res 1024` it will most likely run.

## Install (test version)
1. Install Pulsar and add the Real Stars mod to your world.
2. Download `TrueBinaryStarPlugin.dll` from the Releases page.
3. Right-click the file, open Properties and tick **Unblock** if it's there.
4. Put it in `%APPDATA%\Pulsar\Legacy\Local\TrueBinaryStarPlugin` (create the folder if needed).
5. Start the game through Pulsar, enable the plugin in the **Plugins** menu and restart.

If something breaks, send the log files from `%APPDATA%\Pulsar\Legacy\Local\TrueBinaryStarPlugin`,
`%APPDATA%\SpaceEngineers\SpaceEngineers.log` and your game version.

## Chat commands
`/star2 sat 0-4`, `/star2 bright 0-4`, `/star2 color R G B`, `/star2 color auto`, `/star2 reset` `/star2 res 1024/2048/4096/8192` `/star2 on/off`
`/star2 res` requires a game restart to take effect

## Known limits
- Uses about 256 MB of VRAM for Star 2 shadow maps at 4096 texture resolution.
- Currently a bug causing star2 to not render shadows after world change. currently requires a restart, as i have to find a fix.

## Legal
Unofficial modification for Space Engineers. Not affiliated with or endorsed by Keen Software House. Space Engineers and its assets belong to Keen Software House. Requires a legally owned copy of the game. The MIT license covers only this plugin's own code.

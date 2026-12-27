# Binary Star (Space Engineers 1 plugin)

Adds a second star with its own light and shadows. Requires Pulsar and the Real Stars mod.

**Early test version.** Lighting, shadows and chat settings work on game version 1.211.018. Other setups are untested.

Logs and settings are in `%APPDATA%\SpaceEngineers\BinaryStar`. The plugin writes `LightDir.BinaryStar.hlsl` and `Star2.hlsli` into the game's `Content\Shaders\Lighting` folder; the original files are not changed.

To build: `dotnet build -c Release -p:Bin64="<your Space Engineers Bin64 folder>"`

## Chat commands
`/star2 sat 0-4`, `/star2 bright 0-4`, `/star2 color R G B`, `/star2 color auto`, `/star2 reset`

## Known limits
- No Star 2 shadows beyond 400 m.
- Only one spotlight casts shadows.
- Uses about 768 MB of VRAM for Star 2 shadow maps.

## Legal
Unofficial modification for Space Engineers. Not affiliated with or endorsed by Keen Software House. Space Engineers and its assets belong to Keen Software House. Requires a legally owned copy of the game. The MIT license covers only this plugin's own code.

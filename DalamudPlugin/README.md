# AetherGotchi Dalamud Plugin

Build with `dotnet build AetherGotchi.csproj -c Debug --no-restore`. The device is drawn directly on Dalamud's foreground draw list with integer pixel scaling. Drag the casing to move it. Click A, B, or C to control the pet. Right click the casing for the A+C chord.

`/gotchi` and Dalamud's Open button toggle the device. `/gotchi settings` opens Settings. Settings provide x1 through x5 scaling, volume, the Design Gallery button, and a progress reset guarded by Ctrl+Shift.

The gallery shows only 1:1 design previews. Clicking a preview applies it immediately and leaves the gallery open. Click a star in a preview's upper right corner to pin that design to the top. Favorites persist in plugin configuration. On opening the gallery, the plugin checks `NeoGriever/AetherGotchiDesigns` with a cached ETag and downloads only missing `_vN.png` files. It displays the latest version of each design family. Local files are stored in the plugin configuration `designs/` directory.

Sprite definitions are in `Assets/Sprites/`. Edit the JSON files there, then rebuild Debug. The browser build syncs the same definitions into `src/data.js`. Simulation state advances while the device is hidden and across offline time. Audio events play independently of device visibility; the bundled OGG files are silent placeholders.

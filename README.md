# AetherGotchi Dalamud Plugin

<img src="images/icon.png" alt="AetherGotchi logo" width="160">

Build with `dotnet build AetherGotchi.csproj -c Debug --no-restore`. The device is drawn in its transparent ImGui window with integer pixel scaling, so it follows Dalamud's window order and its context menu appears above it. Input passes through pixels outside the design ID mask. Drag the casing to move it. Click A, B, or C to control the pet. Right click the casing to open Hide, Scale, Design, and Settings.

`/gotchi` and Dalamud's Open button toggle the device. `/gotchi settings` opens Settings. Settings provide x1 through x5 scaling, volume, and a progress reset guarded by Ctrl+Shift. The context menu opens the Design Gallery.

Settings also offer optional clickable menu icons. With this enabled, the first click selects an icon and the second click on the same icon activates it. Clicking another icon selects that one instead. The physical A, B, and C buttons remain available.

The optional Pin to top setting keeps the device above other windows. While its context menu is open, normal window ordering applies so the menu remains usable.

When the pet has died, hold the middle (B) button for five seconds to start a new egg. A short particle transition plays on the LCD. Releasing the button early or moving off it cancels the hold.

The gallery sizes itself to its 1:1 design previews cropped to the visible ID mask and shows each design's name. Clicking a preview applies it immediately and leaves the gallery open. Click a star in a preview's upper right corner to pin that design to the top. Favorites persist in plugin configuration. On opening the gallery, the plugin checks `NeoGriever/AetherGotchiDesigns` with a cached ETag and downloads missing or changed `_vN.png` files. It displays the latest version of each design family. Local files are stored in the plugin configuration `designs/` directory. Legacy 70 × 90 designs are padded and cropped in memory.

Sprite definitions are in `Assets/Sprites/`. Edit the JSON files there, then rebuild Debug. The browser build syncs the same definitions into `src/data.js`. Design metadata supports one or three 4 × 4 button textures, `lcdBg`, `lcdInk`, and `lcdInactive` with optional alpha. Older designs retain their original colors. Simulation state advances while the device is hidden and across offline time. Audio events play independently of device visibility; the bundled OGG files are silent placeholders.

# AetherGotchi

A pixel art virtual pet for the browser and the Final Fantasy XIV Dalamud plugin. The plugin simulation persists its state and advances while hidden and across offline time.

## Project layout

| Path | Purpose |
| --- | --- |
| `src/` | Browser simulation, rendering, design codec, and editor |
| `DalamudPlugin/` | Dalamud plugin source and bundled assets |
| `DalamudPlugin/Assets/Sprites/` | Shared pixel sprite definitions |
| `DesignRepository/` | Files published to `NeoGriever/AetherGotchiDesigns` |
| `assets/Tiger_Classic_v1.png` | Bundled 1:1 design preview with embedded metadata |

Run `npm run dev` for the browser app and `npm run build` to generate browser bundles. Build the plugin with `dotnet build DalamudPlugin/AetherGotchi.csproj -c Debug --no-restore`. `DalamudPlugin/install.sh` copies the plugin to `../../Dalamud/plugins/AetherGotchi/` and builds Debug there.

The design PNG is a 70 × 90 preview. Its `Aethergotchi` iTXt metadata contains the mask, button positions, primary and secondary textures, and an optional 136 × 136 display texture. The editor exports filenames with `_vN.png`. The plugin stores designs in its configuration directory and shows the latest local version of each design family.

Run `fish publish-repositories.fish` in an authenticated environment to create and push the public repositories `NeoGriever/AetherGotchi` and `NeoGriever/AetherGotchiDesigns`. The plugin reads the designs repository without a GitHub token.

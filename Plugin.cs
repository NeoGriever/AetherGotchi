using Dalamud.Bindings.ImGui;
using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using System.Numerics;

namespace AetherGotchi;

public sealed class Plugin : IDalamudPlugin
{
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commands;
    private readonly IFramework framework;
    private readonly DesignLibrary designs;
    private readonly DeviceRenderer renderer;
    private readonly PetSimulation simulation;
    private readonly DeviceController controller;
    private readonly SoundService sounds;
    private readonly PluginConfig config;
    private bool visible;
    private bool settings;
    private bool gallery;
    private Task? galleryRefresh;

    public string Name => "AetherGotchi";

    public Plugin(IDalamudPluginInterface pluginInterface, ICommandManager commands, IFramework framework)
    {
        this.pluginInterface = pluginInterface;
        this.commands = commands;
        this.framework = framework;
        config = pluginInterface.GetPluginConfig() as PluginConfig ?? new PluginConfig();
        config.Scale = Math.Clamp(MathF.Round(config.Scale), 1f, 5f);
        config.Volume = Math.Clamp(config.Volume, 0.01f, 1f);
        config.Pet ??= new PetState();
        config.Pet.Migrate();
        var assets = Path.Combine(pluginInterface.AssemblyLocation.DirectoryName!, "Assets");
        simulation = new PetSimulation(Path.Combine(assets, "rules.json"));
        renderer = new DeviceRenderer(Path.Combine(assets, "Sprites"));
        sounds = new SoundService(assets);
        controller = new DeviceController(simulation, () => config.Pet, kind => sounds.Play(kind, config.Volume), Save);
        designs = new DesignLibrary(pluginInterface.GetPluginConfigDirectory(), assets);
        config.FavoriteDesigns ??= new List<string>();
        if (config.DesignFile == "Tiger_Classic.png") config.DesignFile = "Tiger_Classic_v1.png";
        SelectLatestDesign();
        config.Pet.Paused = false;
        var oldCalls = ActiveCalls();
        var oldPhase = config.Pet.Phase;
        var oldCharacter = config.Pet.Character;
        simulation.Advance(config.Pet, DateTime.UtcNow);
        if (oldPhase != config.Pet.Phase || oldCharacter != config.Pet.Character)
            sounds.Play(config.Pet.Phase == "DEAD" ? "death" : oldPhase == "EGG" ? "hatch" : "evolution", config.Volume);
        else if (HasNewCall(oldCalls)) sounds.Play("attention", config.Volume);
        Save();
        commands.AddHandler("/gotchi", new CommandInfo(OnCommand) { HelpMessage = "/gotchi [settings]" });
        framework.Update += OnUpdate;
        pluginInterface.UiBuilder.Draw += Draw;
        pluginInterface.UiBuilder.OpenMainUi += OpenDevice;
        pluginInterface.UiBuilder.OpenConfigUi += OpenSettings;
    }

    private void SelectLatestDesign()
    {
        var family = DesignLibrary.Family(config.DesignFile);
        var entry = designs.Designs.FirstOrDefault(d => DesignLibrary.Family(d.File) == family)
            ?? designs.Designs.FirstOrDefault();
        if (entry is null || !designs.Select(entry.File)) return;
        if (config.DesignFile != entry.File) { config.DesignFile = entry.File; Save(); }
    }
    private void OnCommand(string _, string args)
    {
        var option = args.Trim();
        if (option.Equals("settings", StringComparison.OrdinalIgnoreCase)) OpenSettings();
        else if (option.Length == 0) ToggleDevice();
    }
    private void ToggleDevice()
    {
        visible = !visible;
        if (!visible) renderer.CancelInput();
    }
    private void OpenDevice() => ToggleDevice();
    private void OpenSettings() { designs.RefreshLocal(); SelectLatestDesign(); settings = true; }
    private void OpenGallery()
    {
        if (gallery) return;
        designs.RefreshLocal();
        SelectLatestDesign();
        gallery = true;
        if (galleryRefresh is null || galleryRefresh.IsCompleted)
            galleryRefresh = designs.RefreshRepositoryAsync(CancellationToken.None);
    }
    private void Save() => pluginInterface.SavePluginConfig(config);
    private HashSet<string> ActiveCalls() => config.Pet.Calls
        .Where(call => !call.Value.Missed).Select(call => call.Key).ToHashSet();
    private bool HasNewCall(HashSet<string> previous) => config.Pet.Calls
        .Any(call => !call.Value.Missed && !previous.Contains(call.Key));
    private void OnUpdate(IFramework _)
    {
        var now = DateTime.UtcNow;
        var phase = config.Pet.Phase; var character = config.Pet.Character;
        var activeCalls = ActiveCalls();
        if (simulation.Advance(config.Pet, now))
        {
            if (phase != config.Pet.Phase || character != config.Pet.Character)
            {
                controller.Home(true);
                if (config.Pet.Phase != "DEAD")
                    controller.Animate(phase == "EGG" ? "HATCH" : "EVOLUTION", character);
                sounds.Play(config.Pet.Phase == "DEAD" ? "death" : phase == "EGG" ? "hatch" : "evolution", config.Volume);
            }
            else if (HasNewCall(activeCalls)) sounds.Play("attention", config.Volume);
            Save();
        }
        controller.Update(now);
    }
    private void Draw()
    {
        if (galleryRefresh is { IsCompleted: true })
        {
            _ = galleryRefresh.Exception;
            galleryRefresh = null;
            designs.RefreshLocal();
            SelectLatestDesign();
        }
        if (visible && designs.Current is { } design)
            renderer.Draw(config, design, controller, controller.Press,
                () => controller.Rebirth(() => config.Pet = simulation.Fresh(DateTime.UtcNow)),
                () => { visible = false; renderer.CancelInput(); },
                SetScale, OpenGallery, OpenSettings, Save, settings || gallery);
        if (settings) DrawSettings();
        if (gallery) DrawGallery();
    }

    private void SetScale(int scale)
    {
        scale = Math.Clamp(scale, 1, 5);
        var previous = Math.Clamp((int)MathF.Round(config.Scale), 1, 5);
        if (scale == previous) return;
        if (designs.Current is { } design)
        {
            var viewport = ImGui.GetIO().DisplaySize;
            var halfDifference = (scale - previous) / 2f;
            config.X = MathF.Round(Math.Clamp(config.X - design.Metadata.BodyWidth * halfDifference,
                0, Math.Max(0, viewport.X - design.Metadata.BodyWidth * scale)));
            config.Y = MathF.Round(Math.Clamp(config.Y - design.Metadata.BodyHeight * halfDifference,
                0, Math.Max(0, viewport.Y - design.Metadata.BodyHeight * scale)));
        }
        config.Scale = scale;
        Save();
    }

    private void DrawSettings()
    {
        if (config.PinToTop) ImGui.SetNextWindowFocus();
        if (!ImGui.Begin("AetherGotchi Settings", ref settings, ImGuiWindowFlags.AlwaysAutoResize)) { ImGui.End(); return; }
        ImGui.TextUnformatted("Scale");
        for (var scale = 1; scale <= 5; scale++)
        {
            if (scale > 1) ImGui.SameLine();
            var active = config.Scale == scale;
            if (active) ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(.25f, .52f, .42f, 1f));
            if (ImGui.Button($"x{scale}", new Vector2(44, 0))) SetScale(scale);
            if (active) ImGui.PopStyleColor();
        }
        var volume = config.Volume;
        if (ImGui.SliderFloat("Volume", ref volume, 0.01f, 1f, "%.2f")) { config.Volume = Math.Max(0.01f, volume); Save(); }
        var clickableMenuIcons = config.ClickableMenuIcons;
        if (ImGui.Checkbox("Clickable menu icons", ref clickableMenuIcons))
        { config.ClickableMenuIcons = clickableMenuIcons; renderer.CancelInput(); Save(); }
        var pinToTop = config.PinToTop;
        if (ImGui.Checkbox("Pin to top", ref pinToTop))
        { config.PinToTop = pinToTop; Save(); }
        if (ImGui.GetIO().KeyCtrl && ImGui.GetIO().KeyShift && ImGui.Button("Reset Progress"))
        { config.Pet = simulation.Fresh(DateTime.UtcNow); controller.Home(true); renderer.CancelInput(); Save(); }
        ImGui.End();
    }

    private void DrawGallery()
    {
        if (config.PinToTop && !settings) ImGui.SetNextWindowFocus();
        var ordered = designs.Designs.OrderByDescending(d => config.FavoriteDesigns.Contains(DesignLibrary.Family(d.File)))
            .ThenBy(d => d.File, StringComparer.OrdinalIgnoreCase).ToArray();
        const float gap = 6f;
        const float padding = 8f;
        var previewWidth = ordered.Length == 0 ? 70 : ordered.Max(d => d.Metadata.BodyWidth);
        var previewHeight = ordered.Length == 0 ? 90 : ordered.Max(d => d.Metadata.BodyHeight);
        var names = ordered.Select(d => d.Metadata.Name.Length > 0 ? d.Metadata.Name :
            DesignLibrary.Family(d.File).Replace('_', ' ')).ToArray();
        var nameWidth = names.Length == 0 ? 0f : names.Max(name => ImGui.CalcTextSize(name).X);
        var cellWidth = MathF.Ceiling(MathF.Max(previewWidth + 34, nameWidth + 16));
        var cellHeight = MathF.Ceiling(previewHeight + ImGui.GetTextLineHeight() + 18);
        var viewport = ImGui.GetIO().DisplaySize;
        var availableWidth = MathF.Max(cellWidth, viewport.X - 32 - 2 * padding - ImGui.GetStyle().ScrollbarSize);
        var fittingColumns = Math.Max(1, (int)MathF.Floor((availableWidth + gap) / (cellWidth + gap)));
        var columns = Math.Min(Math.Min(4, (int)Math.Ceiling(Math.Sqrt(Math.Max(1, ordered.Length)))), fittingColumns);
        var rows = Math.Max(1, (ordered.Length + columns - 1) / columns);
        var contentWidth = columns * cellWidth + (columns - 1) * gap;
        var contentHeight = rows * cellHeight + (rows - 1) * gap;
        var fullHeight = contentHeight + ImGui.GetFrameHeight() + 2 * padding + 4;
        var windowHeight = MathF.Min(fullHeight, MathF.Max(120, viewport.Y - 32));
        var scrollbarWidth = fullHeight > windowHeight ? ImGui.GetStyle().ScrollbarSize : 0f;
        ImGui.SetNextWindowSize(new Vector2(contentWidth + 2 * padding + scrollbarWidth, windowHeight), ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(padding));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(gap));
        if (!ImGui.Begin("Design Gallery", ref gallery))
        {
            ImGui.End();
            ImGui.PopStyleVar(2);
            return;
        }
        var mouse = ImGui.GetMousePos();
        for (var i = 0; i < ordered.Length; i++)
        {
            var entry = ordered[i];
            if (i % columns != 0) ImGui.SameLine(0, gap);
            ImGui.PushID(entry.File);
            var start = ImGui.GetCursorScreenPos();
            var clicked = ImGui.InvisibleButton("##Design", new Vector2(cellWidth, cellHeight));
            var hovered = ImGui.IsItemHovered();
            var selected = config.DesignFile == entry.File;
            var family = DesignLibrary.Family(entry.File);
            var favorite = config.FavoriteDesigns.Contains(family);
            var draw = ImGui.GetWindowDrawList();
            if (selected || hovered)
                draw.AddRectFilled(start, start + new Vector2(cellWidth, cellHeight),
                    selected ? 0x304CC99Au : 0x20FFFFFFu, 5f);
            var previewX = start.X + (cellWidth - entry.Metadata.BodyWidth) / 2;
            var previewY = start.Y + 5 + (previewHeight - entry.Metadata.BodyHeight) / 2;
            DeviceRenderer.DrawPreview(draw, entry.Runs, new Vector2(previewX, previewY), 1);
            var name = names[i];
            draw.AddText(new Vector2(start.X + (cellWidth - ImGui.CalcTextSize(name).X) / 2,
                start.Y + previewHeight + 10), selected ? 0xFFB4E8CCu : 0xFFDDDDDDu, name);
            var star = start + new Vector2(cellWidth - 23, 3);
            var onStar = hovered && mouse.X >= star.X - 2 && mouse.X < star.X + 20 &&
                mouse.Y >= star.Y && mouse.Y < star.Y + 20;
            draw.AddText(star, favorite ? 0xFF5FD6FFu : onStar ? 0xFFFFFFFFu : 0xFF999999u, "★");
            if (hovered) ImGui.SetTooltip(onStar ? favorite ? "Remove favorite" : "Add favorite" : family.Replace('_', ' '));
            if (clicked && onStar)
            {
                if (favorite) config.FavoriteDesigns.Remove(family);
                else config.FavoriteDesigns.Add(family);
                Save();
            }
            else if (clicked && designs.Select(entry.File))
            { config.DesignFile = entry.File; Save(); }
            ImGui.PopID();
        }
        ImGui.End();
        ImGui.PopStyleVar(2);
    }

    public void Dispose()
    {
        pluginInterface.UiBuilder.Draw -= Draw;
        pluginInterface.UiBuilder.OpenMainUi -= OpenDevice;
        pluginInterface.UiBuilder.OpenConfigUi -= OpenSettings;
        framework.Update -= OnUpdate;
        commands.RemoveHandler("/gotchi");
        sounds.Dispose();
        Save();
    }
}

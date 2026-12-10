using System.Numerics;
using System.Text.Json;
using System.Diagnostics;
using Dalamud.Bindings.ImGui;

namespace AetherGotchi;

public sealed class DeviceRenderer
{
    private readonly Dictionary<string, Dictionary<string, string[]>> bitmaps;
    private readonly byte[] frame = new byte[32 * 16];
    private bool dragging;
    private bool dragStarted;
    private int pressed = -1;
    private int pressedIcon = -1;
    private long middlePressedAt;
    private Vector2 dragMouse;
    private Vector2 dragOrigin;
    private Vector2 contextPosition;
    private float scaleMenuStep;
    private float scaleMenuInset;
    private bool changedPosition;
    private bool contextMenuOpen;
    private static readonly long ClockOrigin = Stopwatch.GetTimestamp();
    public DeviceRenderer(string spriteDirectory)
    {
        bitmaps = new Dictionary<string, Dictionary<string, string[]>>();
        foreach (var bank in new[] { "pets", "objects", "icons", "font" })
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(spriteDirectory, bank + ".json")));
            bitmaps[bank] = document.RootElement.EnumerateObject().ToDictionary(
                image => image.Name,
                image => ReadSprite(image.Name, image.Value));
        }
    }
    private static string[] ReadSprite(string name, JsonElement rows)
    {
        var image = rows.EnumerateArray().Select(row => row.GetString() ?? "").ToArray();
        if (image.Length == 0 || image[0].Length == 0 ||
            image.Any(row => row.Length != image[0].Length || row.Any(pixel => pixel is not ('0' or '1'))))
            throw new InvalidDataException($"Invalid pixel grid: {name}");
        return image;
    }
    public void CancelInput()
    { dragging = false; dragStarted = false; pressed = -1; pressedIcon = -1; middlePressedAt = 0; changedPosition = false; contextMenuOpen = false; }

    public void Draw(PluginConfig config, Design design, DeviceController ui, Action<int> button,
        Action rebirth, Action hide, Action<int> setScale, Action openGallery, Action openSettings, Action moved,
        bool dialogOpen)
    {
        var scale = Math.Clamp((int)MathF.Round(config.Scale), 1, 5);
        var meta = design.Metadata;
        var size = new Vector2(meta.BodyWidth * scale, meta.BodyHeight * scale);
        var viewport = ImGui.GetIO().DisplaySize;
        var clampedX = MathF.Round(Math.Clamp(config.X, 0, Math.Max(0, viewport.X - size.X)));
        var clampedY = MathF.Round(Math.Clamp(config.Y, 0, Math.Max(0, viewport.Y - size.Y)));
        if (clampedX != config.X || clampedY != config.Y) { config.X = clampedX; config.Y = clampedY; moved(); }
        var origin = new Vector2(clampedX, clampedY);
        var mouse = ImGui.GetMousePos();
        var opaque = IsOpaqueAt(mouse, origin, scale, meta);
        var insideWindow = mouse.X >= origin.X && mouse.Y >= origin.Y &&
            mouse.X < origin.X + size.X && mouse.Y < origin.Y + size.Y;
        ImGui.SetNextWindowPos(origin, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        if (config.PinToTop && !contextMenuOpen && !dialogOpen) ImGui.SetNextWindowFocus();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground |
            ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings |
            ImGuiWindowFlags.NoScrollWithMouse;
        if (config.PinToTop) flags |= ImGuiWindowFlags.NoNavFocus;
        if (insideWindow && !opaque && !dragging && pressed < 0 && pressedIcon < 0)
            flags |= ImGuiWindowFlags.NoInputs;
        var hovered = false;
        if (ImGui.Begin("##AetherGotchiInput", flags))
        {
            ImGui.InvisibleButton("##Device", size);
            hovered = opaque && ImGui.IsItemHovered();
            RenderDevice(config, design, ui, origin, scale);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(13, 9));
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(10, 6));
            ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, 6f);
            if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
            {
                var menuStep = scaleMenuStep > 0 ? scaleMenuStep : ImGui.GetTextLineHeightWithSpacing();
                var padding = ImGui.GetStyle().WindowPadding.Y;
                var minimumY = MathF.Max(0, (scale - 2) * menuStep);
                var requiredHeight = MathF.Max(4 * menuStep + 2 * padding,
                    (7 - scale) * menuStep + 2 * padding);
                var maximumY = MathF.Max(0, viewport.Y - requiredHeight);
                contextPosition = new Vector2(
                    Math.Clamp(mouse.X, 0, MathF.Max(0, viewport.X - 150)),
                    Math.Clamp(mouse.Y, MathF.Min(minimumY, maximumY), maximumY));
                ImGui.OpenPopup("##AetherGotchiContext");
            }
            if (ImGui.IsPopupOpen("##AetherGotchiContext"))
                ImGui.SetNextWindowPos(contextPosition, ImGuiCond.Always);
            if (ImGui.BeginPopup("##AetherGotchiContext"))
            {
                if (ImGui.MenuItem("Hide")) hide();
                var rowHeight = ImGui.GetItemRectSize().Y;
                var scaleClicked = ImGui.Selectable("Scale", false,
                    ImGuiSelectableFlags.DontClosePopups);
                var scaleHovered = ImGui.IsItemHovered();
                var scaleMin = ImGui.GetItemRectMin();
                var scaleMax = ImGui.GetItemRectMax();
                ImGui.GetWindowDrawList().AddText(
                    new Vector2(scaleMax.X - 12, scaleMin.Y + (scaleMax.Y - scaleMin.Y - ImGui.GetTextLineHeight()) / 2),
                    0xFFFFFFFFu, ">");
                if ((scaleHovered || scaleClicked) && !ImGui.IsPopupOpen("##ScaleMenu"))
                    ImGui.OpenPopup("##ScaleMenu");
                if (ImGui.IsPopupOpen("##ScaleMenu"))
                {
                    var parentPos = ImGui.GetWindowPos();
                    var popupX = parentPos.X + ImGui.GetWindowSize().X - 2;
                    if (popupX + 96 > viewport.X) popupX = parentPos.X - 94;
                    var itemStep = scaleMenuStep > 0 ? scaleMenuStep : ImGui.GetTextLineHeightWithSpacing();
                    var popupHeight = 5 * itemStep + 2 * ImGui.GetStyle().WindowPadding.Y;
                    var scaleCenter = (scaleMin.Y + scaleMax.Y) / 2;
                    var firstCenterOffset = scaleMenuInset > 0 ? scaleMenuInset :
                        ImGui.GetStyle().WindowPadding.Y + rowHeight / 2 -
                        2 * ImGui.GetStyle().FramePadding.Y;
                    var targetY = scaleCenter - (scale - 1) * itemStep - firstCenterOffset;
                    targetY = Math.Clamp(targetY, 0f, Math.Max(0f, viewport.Y - popupHeight));
                    ImGui.SetNextWindowPos(new Vector2(popupX, targetY), ImGuiCond.Always);
                }
                var scaleChosen = false;
                if (ImGui.BeginPopup("##ScaleMenu"))
                {
                    var popupTop = ImGui.GetWindowPos().Y;
                    var firstCenter = 0f;
                    for (var option = 1; option <= 5; option++)
                    {
                        if (ImGui.MenuItem($"x{option}", string.Empty, scale == option))
                        {
                            setScale(option);
                            scaleChosen = true;
                        }
                        var center = (ImGui.GetItemRectMin().Y + ImGui.GetItemRectMax().Y) / 2;
                        if (option == 1)
                        {
                            firstCenter = center;
                            scaleMenuInset = center - popupTop;
                        }
                        else if (option == 2) scaleMenuStep = center - firstCenter;
                    }
                    ImGui.EndPopup();
                }
                if (scaleChosen) ImGui.CloseCurrentPopup();
                if (ImGui.MenuItem("Designs ...")) openGallery();
                if (ImGui.MenuItem("Settings ...")) openSettings();
                ImGui.EndPopup();
            }
            contextMenuOpen = ImGui.IsPopupOpen("##AetherGotchiContext");
            ImGui.PopStyleVar(3);
        }
        ImGui.End();
        ImGui.PopStyleVar(2);
        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            pressedIcon = config.ClickableMenuIcons ? IconAt(mouse, origin, scale, meta) : -1;
            pressed = pressedIcon < 0 ? ButtonAt(mouse, origin, scale, meta) : -1;
            middlePressedAt = pressed == 1 && config.Pet.Phase == "DEAD" ? Stopwatch.GetTimestamp() : 0;
            if (pressed < 0 && pressedIcon < 0 && ButtonAt(mouse, origin, scale, meta, 8f) < 0)
            { dragging = true; dragStarted = false; dragMouse = mouse; dragOrigin = origin; changedPosition = false; }
        }
        if (middlePressedAt != 0 && pressed == 1 && ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            if (config.Pet.Phase != "DEAD" || ButtonAt(mouse, origin, scale, meta) != 1)
                middlePressedAt = 0;
            else if (Stopwatch.GetElapsedTime(middlePressedAt).TotalSeconds >= 5)
            {
                pressed = -1;
                middlePressedAt = 0;
                rebirth();
            }
        }
        if (dragging && ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            var delta = mouse - dragMouse;
            if (!dragStarted && delta.LengthSquared() >= 36f) dragStarted = true;
            if (dragStarted)
            {
                var next = dragOrigin + delta;
                config.X = MathF.Round(Math.Clamp(next.X, 0, Math.Max(0, viewport.X - size.X)));
                config.Y = MathF.Round(Math.Clamp(next.Y, 0, Math.Max(0, viewport.Y - size.Y)));
                changedPosition |= origin.X != config.X || origin.Y != config.Y;
                origin = new Vector2(config.X, config.Y);
            }
        }
        if (ImGui.IsMouseReleased(ImGuiMouseButton.Left))
        {
            if (pressed >= 0 && ButtonAt(mouse, origin, scale, meta) == pressed) button(pressed);
            if (pressedIcon >= 0 && config.ClickableMenuIcons &&
                IconAt(mouse, origin, scale, meta) == pressedIcon) ui.ClickMenuIcon(pressedIcon);
            pressed = -1;
            pressedIcon = -1;
            middlePressedAt = 0;
            if (dragging && changedPosition) moved();
            dragging = false;
            dragStarted = false;
        }
    }

    private void RenderDevice(PluginConfig config, Design design, DeviceController ui, Vector2 origin, int scale)
    {
        var meta = design.Metadata;
        var renderOrigin = origin;
        var draw = ImGui.GetWindowDrawList();
        DrawPreview(draw, design.Runs, renderOrigin, scale);
        foreach (var run in design.DisplayRuns[scale])
        {
            var a = renderOrigin + new Vector2((meta.LcdX - meta.BodyX) * scale + run.X,
                (meta.LcdY - meta.BodyY) * scale + run.Y);
            draw.AddRectFilled(a,
                renderOrigin + new Vector2((meta.LcdX - meta.BodyX) * scale + run.X + run.Length,
                    (meta.LcdY - meta.BodyY) * scale + run.Y + 1), run.Color);
        }
        Compose(config.Pet, ui, (long)Stopwatch.GetElapsedTime(ClockOrigin).TotalMilliseconds);
        var ink = ToImGui(meta.Ink);
        for (var y = 0; y < 16; y++) for (var x = 0; x < 32; x++)
        {
            if (frame[y * 32 + x] == 0) continue;
            var p = renderOrigin + new Vector2((meta.LcdX - meta.BodyX + 1 + x) * scale,
                (meta.LcdY - meta.BodyY + 9 + y) * scale);
            draw.AddRectFilled(p, p + new Vector2(scale), ink);
        }
        var segments = (ui.Selection >= 0 ? 1 << ui.Selection : 0) |
            (config.Pet.Calls.Values.Any(c => !c.Missed) ? 128 : 0);
        if (config.Pet.Phase == "DEAD") segments = 0;
        var inactive = meta.InactiveInk is { } inactiveInk ? ToImGui(inactiveInk) : InactiveIconColor(meta.Background);
        for (var n = 0; n < 8; n++)
        {
            var icon = Bitmap("icons", IconName(n));
            var x0 = meta.LcdX - meta.BodyX + 2 + n % 4 * 8;
            var y0 = meta.LcdY - meta.BodyY + (n < 4 ? 1 : 26);
            var color = (segments & (1 << n)) != 0 ? ink : inactive;
            for (var y = 0; y < icon.Length; y++) for (var x = 0; x < icon[y].Length; x++)
                if (icon[y][x] == '1')
                {
                    var p = renderOrigin + new Vector2((x0 + x) * scale, (y0 + y) * scale);
                    draw.AddRectFilled(p, p + new Vector2(scale), color);
                }
        }
        var mouse = ImGui.GetMousePos();
        var hoveredButton = !dragging && ImGui.IsItemHovered() &&
            IsOpaqueAt(mouse, renderOrigin, scale, meta)
            ? ButtonAt(mouse, renderOrigin, scale, meta) : -1;
        if (hoveredButton >= 0)
        {
            var button = meta.Buttons[hoveredButton];
            var mask = design.ButtonMasks[hoveredButton];
            for (var y = 0; y < 4; y++) for (var x = 0; x < 4; x++)
            {
                if (!mask[y * 4 + x]) continue;
                var p = renderOrigin + new Vector2(
                    (button.X - meta.BodyX - 2 + x) * scale,
                    (button.Y - meta.BodyY - 2 + y) * scale);
                draw.AddRectFilled(p, p + new Vector2(scale), 0x55000000u);
            }
        }
    }

    public static void DrawPreview(ImDrawListPtr draw, PixelRun[] runs, Vector2 origin, int scale)
    {
        foreach (var run in runs)
        {
            var a = origin + new Vector2(run.X * scale, run.Y * scale);
            draw.AddRectFilled(a, origin + new Vector2((run.X + run.Length) * scale, (run.Y + 1) * scale), run.Color);
        }
    }
    private static int ButtonAt(Vector2 mouse, Vector2 origin, int scale, DesignMetadata meta, float radius = 6f)
    {
        var x = (mouse.X - origin.X) / scale + meta.BodyX;
        var y = (mouse.Y - origin.Y) / scale + meta.BodyY;
        var closest = -1;
        var closestDistance = radius * radius;
        for (var i = 0; i < 3; i++)
        {
            var b = meta.Buttons[i];
            var dx = x - b.X - .5f;
            var dy = y - b.Y - .5f;
            var distance = dx * dx + dy * dy;
            if (distance > closestDistance) continue;
            closest = i;
            closestDistance = distance;
        }
        return closest;
    }
    private static int IconAt(Vector2 mouse, Vector2 origin, int scale, DesignMetadata meta)
    {
        var x = (mouse.X - origin.X) / scale;
        var y = (mouse.Y - origin.Y) / scale;
        for (var i = 0; i < 7; i++)
        {
            var x0 = meta.LcdX - meta.BodyX + 2 + i % 4 * 8;
            var y0 = meta.LcdY - meta.BodyY + (i < 4 ? 1 : 26);
            if (x >= x0 && x < x0 + 7 && y >= y0 && y < y0 + 7) return i;
        }
        return -1;
    }
    private static bool IsOpaqueAt(Vector2 mouse, Vector2 origin, int scale, DesignMetadata meta)
    {
        var x = (int)Math.Floor((mouse.X - origin.X) / scale) + meta.BodyX;
        var y = (int)Math.Floor((mouse.Y - origin.Y) / scale) + meta.BodyY;
        return x is >= 0 and < 130 && y is >= 0 and < 150 && meta.HitMask[y * 130 + x];
    }
    private void Compose(PetState s, DeviceController ui, long elapsedMs)
    {
        Array.Clear(frame);
        var animation = ui.ActiveAnimation();
        if (animation is { Kind: "REBIRTH" } rebirth)
        { DrawRebirth(rebirth.ElapsedMs); return; }
        var screen = s.Phase == "DEAD" ? "DEAD" : ui.Screen;
        var clock = $"{s.Clock / 60:00}:{s.Clock % 60:00}";
        if (screen is "CLOCK" or "CLOCK_SET")
        { Center(clock, 2); if (screen == "CLOCK_SET") Center("SET", 10); return; }
        if (screen == "DEAD")
        { if (ui.DeadAge) { Center("AGE", 0); Center(s.Age + " YR", 9); } else Blit(Bitmap("objects", "ANGEL"), 9, 2); return; }
        if (screen is "FOOD" or "LIGHT")
        {
            var opts = screen == "FOOD" ? new[] { "MEAL", "SNACK" } : new[] { "ON", "OFF" };
            for (var i = 0; i < 2; i++) { if (ui.Menu == i) Blit(Bitmap("objects", "ARROW_RIGHT"), 0, i * 8); Text(opts[i], 7, i * 8 + 1); }
            return;
        }
        if (screen == "STATUS")
        {
            if (ui.Page == 0) { Center(s.Age + " YR", 0); Center(s.Weight + " OZ", 9); }
            else if (ui.Page == 1)
            {
                Center("DISC", 0);
                for (var i = 0; i < 4; i++) for (var y = 8; y < 14; y++) for (var x = 0; x < 6; x++)
                    if (y is 8 or 13 || x is 0 or 5 || i < s.Disc) Put(i * 8 + 1 + x, y);
            }
            else for (var i = 0; i < 4; i++)
            { if (i == 0) Center(ui.Page == 2 ? "HUNGRY" : "HAPPY", 0); Blit(Bitmap("objects", i < (ui.Page == 2 ? s.Hungry : s.Happy) ? "HEART_FULL" : "HEART_EMPTY"), i * 8, 9); }
            return;
        }
        if (screen == "GAME")
        {
            Center((ui.Round + 1) + "/5", 0); Pet(s, 15, 15, ui.Direction == 0);
            if (ui.Direction is not null) Blit(Bitmap("objects", ui.Correct ? "CHECK" : "CROSS"), 26, 8);
            else { Blit(Bitmap("objects", "ARROW_RIGHT"), 0, 9, true); Blit(Bitmap("objects", "ARROW_RIGHT"), 27, 9); }
            return;
        }
        if (screen == "RESULT") { Center(ui.Wins >= 3 ? "WIN" : "LOSE", 0); Center(ui.Wins + "/5", 9); return; }
        if (animation is { } active)
        {
            if (active.Kind is "EVOLUTION" or "HATCH")
                Pet(s, 15, 14, false,
                    active.ElapsedMs / AnimationTiming.EvolutionStepMs % 2 == 0
                        ? active.PreviousCharacter : s.Character);
            else if (active.Kind is "MEAL" or "SNACK")
            {
                var step = AnimationTiming.FeedingStep(active.ElapsedMs);
                Pet(s, 11, 15 - step % 2);
                DrawFood(active.Kind == "MEAL" ? "BREAD" : "CANDY", step);
            }
            else
            {
                var step = active.ElapsedMs / AnimationTiming.CareStepMs;
                Pet(s, 11, (active.Kind == "HAPPY" ? 13 : 15) - (step % 2), active.Kind == "REFUSE" && step % 2 == 0);
                var objectName = active.Kind switch { "MEDICINE" => "SYRINGE", "CLEAN" => "WAVE", "DISCIPLINE" => "ANGER", "REFUSE" => "CROSS", "HAPPY" => "HEART_FULL", "LIGHT_ON" => "Z", "LIGHT_OFF" => "Z", _ => "" };
                Blit(Bitmap("objects", objectName), 23, 6);
            }
            return;
        }
        if (s.Phase == "EGG")
        {
            var x = 14 + AnimationTiming.PingPong(elapsedMs, AnimationTiming.IdleStepMs, 3);
            Pet(s, x, 13, false, s.StageAge >= 4 ? "EGG_CRACK" : "EGG");
            return;
        }
        if (!s.Light) return;
        if (s.Asleep) { Pet(s, 12, 13); Blit(Bitmap("objects", "BLANKET"), 6, 12); Blit(Bitmap("objects", "Z"), 24, 1); return; }
        var count = s.PoopTimes.Count;
        var motion = AnimationTiming.PingPong(elapsedMs, AnimationTiming.IdleStepMs, 3);
        var turning = elapsedMs / AnimationTiming.IdleStepMs % 4 >= 2;
        Pet(s, (count > 0 ? 9 : 15) + motion - 1, 14, turning);
        if (s.Sick > 0) Blit(Bitmap("objects", "SKULL"), 24, 0);
        else if (s.Calls.ContainsKey("DISCIPLINE")) Blit(Bitmap("objects", "ANGER"), 24, 0);
        else if (s.Happy == 0) Blit(Bitmap("objects", "TEAR"), 24, 0);
        for (var i = 0; i < count; i++) Blit(Bitmap("objects", "POOP"), i % 2 == 0 ? 27 : 21, i < 2 ? 11 : 5);
    }
    private void DrawRebirth(int elapsedMs)
    {
        if (elapsedMs < 450) Blit(Bitmap("objects", "ANGEL"), 9, 2);
        if (elapsedMs >= 850) Blit(Bitmap("pets", "EGG"), 13, 5);

        // Fixed particle paths keep the transition stable across redraws and display scales.
        for (var i = 0; i < 32; i++)
        {
            var start = i * 67 % 32;
            var end = (i * 43 + 11) % 32;
            var yStart = (i * 29 + 3) % 16;
            var yEnd = (i * 17 + 7) % 16;
            var offset = i * 31 % 420;
            var progress = Math.Clamp((elapsedMs - offset) / 800f, 0f, 1f);
            if (progress <= 0 || progress >= 1) continue;
            var x = (int)MathF.Round(start + (end - start) * progress);
            var y = (int)MathF.Round(yStart + (yEnd - yStart) * progress);
            Put(x, y);
            if (i % 5 == 0) Put(x, y + 1);
        }
    }
    private void Pet(PetState s, int x, int y, bool flip = false, string? name = null)
    {
        var image = Bitmap("pets", name ?? s.Character);
        if (image.Length == 0) return;
        Blit(image, (int)Math.Floor(x - (image[0].Length - 1) / 2.0), y - image.Length + 1, flip);
    }
    private void DrawFood(string name, int step)
    {
        var image = Bitmap("objects", name);
        if (image.Length == 0) return;
        var width = image[0].Length;
        var remaining = AnimationTiming.VisibleFoodColumns(width, step);
        var eaten = width - remaining;
        for (var y = 0; y < image.Length; y++)
            for (var x = eaten; x < width; x++)
                if (image[y][x] == '1') Put(18 + x, 7 + y);
    }
    private void Center(string value, int y) => Text(value, (32 - (value.Length * 4 - 1)) / 2, y);
    private void Text(string value, int x, int y)
    { foreach (var c in value.ToUpperInvariant()) { Blit(Bitmap("font", c.ToString()), x, y); x += 4; } }
    private string[] Bitmap(string bank, string name)
    {
        return bitmaps.TryGetValue(bank, out var group) && group.TryGetValue(name, out var image) ? image : [];
    }
    private void Put(int x, int y) { if (x is >= 0 and < 32 && y is >= 0 and < 16) frame[y * 32 + x] = 1; }
    private void Blit(string[] image, int x, int y, bool flip = false)
    { for (var j = 0; j < image.Length; j++) for (var i = 0; i < image[j].Length; i++)
        if (image[j][flip ? image[j].Length - 1 - i : i] == '1') Put(x + i, y + j); }
    private static uint ToImGui(uint rgba) => (rgba & 0xFF000000u) | ((rgba & 0xFF) << 16) | (rgba & 0xFF00) | ((rgba >> 16) & 0xFF);
    private static uint InactiveIconColor(RgbColor bg)
    {
        byte Dim(byte value) => (byte)Math.Round(value * .82, MidpointRounding.AwayFromZero);
        return 0xFF000000u | ((uint)Dim(bg.B) << 16) | ((uint)Dim(bg.G) << 8) | Dim(bg.R);
    }
    private static string IconName(int index) => index switch { 0 => "FOOD", 1 => "LIGHT", 2 => "GAME", 3 => "MEDICINE", 4 => "BATHROOM", 5 => "STATUS", 6 => "DISCIPLINE", _ => "ATTENTION" };
}

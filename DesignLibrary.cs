using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace AetherGotchi;

public sealed class DesignLibrary
{
    private const string RepositoryUrl = "https://api.github.com/repos/NeoGriever/AetherGotchiDesigns/contents/designs";
    private static readonly Regex VersionedName = new(@"^(.+)_v([1-9][0-9]*)\.png$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private readonly string directory;
    private readonly string indexPath;
    private readonly DesignMetadata fallbackMetadata;
    private readonly List<Design> designs = new();
    public string DirectoryPath => directory;
    public IReadOnlyList<Design> Designs => designs;
    public Design? Current { get; private set; }

    public DesignLibrary(string configDirectory, string assetDirectory)
    {
        directory = Path.Combine(configDirectory, "designs");
        System.IO.Directory.CreateDirectory(directory);
        indexPath = Path.Combine(configDirectory, "design-gallery-index.json");
        var oldFile = Path.Combine(directory, "Tiger_Classic.png");
        var installed = Path.Combine(directory, "Tiger_Classic_v1.png");
        if (!File.Exists(installed))
        {
            if (File.Exists(oldFile)) File.Move(oldFile, installed);
            else File.Copy(Path.Combine(assetDirectory, "Designs", "Tiger_Classic_v1.png"), installed);
        }
        fallbackMetadata = ReadMetadata(File.ReadAllBytes(Path.Combine(assetDirectory, "Designs", "Tiger_Classic_v1.png")));
        foreach (var path in System.IO.Directory.GetFiles(directory, "*.png"))
        {
            if (VersionedName.IsMatch(Path.GetFileName(path))) continue;
            var versioned = Path.Combine(directory, Path.GetFileNameWithoutExtension(path) + "_v1.png");
            if (!File.Exists(versioned)) File.Move(path, versioned);
        }
        RefreshLocal();
    }

    public void RefreshLocal()
    {
        var selectedFile = Current?.File;
        designs.Clear();
        foreach (var path in System.IO.Directory.GetFiles(directory, "*.png").Order())
        {
            if (Version(Path.GetFileName(path)) == 0) continue;
            try { designs.Add(LoadDesign(path)); }
            catch { }
        }
        var latest = designs.GroupBy(d => Family(d.File), StringComparer.OrdinalIgnoreCase)
            .Select(group => group.MaxBy(d => Version(d.File))!).ToArray();
        designs.Clear();
        designs.AddRange(latest.OrderBy(d => d.File, StringComparer.OrdinalIgnoreCase));
        Current = designs.FirstOrDefault(d => d.File == selectedFile);
    }

    public bool Select(string file)
    {
        if (Path.GetFileName(file) != file) return false;
        Current = designs.FirstOrDefault(d => d.File == file);
        return Current is not null;
    }

    public static string Family(string file)
    {
        var match = VersionedName.Match(file);
        return match.Success ? match.Groups[1].Value : Path.GetFileNameWithoutExtension(file);
    }
    private static int Version(string file) =>
        int.TryParse(VersionedName.Match(file).Groups[2].Value, out var version) ? version : 0;

    private Design LoadDesign(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length > 2_000_000) throw new InvalidDataException("Design too large");
        using var preview = Image.Load<Rgba32>(bytes);
        if (preview.Width < 1 || preview.Width > 130 || preview.Height < 1 || preview.Height > 150)
            throw new InvalidDataException("Preview size");
        DesignMetadata meta;
        try { meta = ReadMetadata(bytes); }
        catch (InvalidDataException) when (preview.Width == 70)
        {
            var left = 70; var top = 90; var right = -1; var bottom = -1;
            var hitMask = new bool[130 * 150];
            for (var y = 0; y < 90; y++) for (var x = 0; x < 70; x++)
                if (preview[x, y].A > 0)
                { hitMask[(y + 30) * 130 + x + 30] = true;
                  left = Math.Min(left, x); top = Math.Min(top, y);
                  right = Math.Max(right, x); bottom = Math.Max(bottom, y); }
            if (right < left) throw new InvalidDataException("Empty design");
            using var texture = new Image<Rgba32>(136, 136);
            for (var y = 0; y < 136; y++) for (var x = 0; x < 136; x++)
                texture[x, y] = preview[fallbackMetadata.LcdX - 30 + x / 4,
                    fallbackMetadata.LcdY - 30 + y / 4];
            using var stream = new MemoryStream();
            texture.SaveAsPng(stream);
            meta = fallbackMetadata with { BodyX = left + 30, BodyY = top + 30,
                BodyWidth = right - left + 1, BodyHeight = bottom - top + 1,
                DisplayTexturePng = stream.ToArray(), HitMask = hitMask };
        }
        using var display = meta.DisplayTexturePng is null ? null : Image.Load<Rgba32>(meta.DisplayTexturePng);
        if (display is not null && (display.Width != 136 || display.Height != 136))
            throw new InvalidDataException("Display texture size");
        if (meta.ButtonTextures is not null)
            foreach (var textureBytes in meta.ButtonTextures)
            {
                if (textureBytes is null) continue;
                using var button = Image.Load<Rgba32>(textureBytes);
                if (button.Width != 4 || button.Height != 4) throw new InvalidDataException("Button texture size");
            }
        var displayRuns = Enumerable.Range(1, 5).ToDictionary(scale => scale,
            scale => BuildDisplayRuns(meta, display, scale));
        return new Design(Path.GetFileName(path), meta, BuildPreviewRuns(preview, meta), displayRuns,
            BuildButtonMasks(preview, meta));
    }

    private static bool[][] BuildButtonMasks(Image<Rgba32> preview, DesignMetadata meta)
    {
        var offsetX = meta.PreviewCropped ? meta.BodyX : preview.Width == 70 ? 30 : 0;
        var offsetY = meta.PreviewCropped ? meta.BodyY : preview.Height == 90 ? 30 : 0;
        var masks = new bool[3][];
        for (var i = 0; i < masks.Length; i++)
        {
            masks[i] = new bool[16];
            var textureBytes = meta.ButtonTextures is { Length: > 0 } textures
                ? textures[Math.Min(i, textures.Length - 1)] : null;
            using var texture = textureBytes is null ? null : Image.Load<Rgba32>(textureBytes);
            for (var y = 0; y < 4; y++) for (var x = 0; x < 4; x++)
            {
                var button = meta.Buttons[i];
                var px = button.X - 2 + x - offsetX;
                var py = button.Y - 2 + y - offsetY;
                masks[i][y * 4 + x] = texture is not null ? texture[x, y].A > 0 :
                    px >= 0 && px < preview.Width && py >= 0 && py < preview.Height &&
                    preview[px, py].A > 0;
            }
        }
        return masks;
    }

    private static PixelRun[] BuildPreviewRuns(Image<Rgba32> image, DesignMetadata meta)
    {
        var runs = new List<PixelRun>();
        var offset = meta.PreviewCropped ? meta.BodyX : image.Width == 70 ? 30 : 0;
        var offsetY = meta.PreviewCropped ? meta.BodyY : image.Height == 90 ? 30 : 0;
        for (var y = 0; y < meta.BodyHeight; y++) for (var x = 0; x < meta.BodyWidth;)
        {
            var c = image[x + meta.BodyX - offset, y + meta.BodyY - offsetY];
            if (c.A == 0) { x++; continue; }
            var start = x++;
            while (x < meta.BodyWidth && image[x + meta.BodyX - offset, y + meta.BodyY - offsetY].Equals(c)) x++;
            runs.Add(new PixelRun(start, y, x - start, Pack(c.R, c.G, c.B, c.A)));
        }
        return runs.ToArray();
    }

    private static PixelRun[] BuildDisplayRuns(DesignMetadata meta, Image<Rgba32>? texture, int scale)
    {
        var runs = new List<PixelRun>();
        var size = 34 * scale;
        var background = meta.Background;
        for (var y = 0; y < size; y++) for (var x = 0; x < size;)
        {
            if (!meta.DisplayMask[y / scale * 34 + x / scale]) { x++; continue; }
            var c = Sample(x, y); var start = x++;
            while (x < size && meta.DisplayMask[y / scale * 34 + x / scale] && Sample(x, y) == c) x++;
            runs.Add(new PixelRun(start, y, x - start, c));
        }
        return runs.ToArray();

        uint Sample(int x, int y)
        {
            if (texture is null) return Pack(background.R, background.G, background.B);
            var sx = Math.Min(135, (2 * x + 1) * 136 / (2 * size));
            var sy = Math.Min(135, (2 * y + 1) * 136 / (2 * size));
            var p = texture[sx, sy];
            var a = p.A;
            byte Blend(byte foreground, byte baseColor) =>
                (byte)((foreground * a + baseColor * (255 - a) + 127) / 255);
            return Pack(Blend(p.R, background.R), Blend(p.G, background.G), Blend(p.B, background.B));
        }
    }

    private static uint Pack(byte r, byte g, byte b, byte a = 255) =>
        ((uint)a << 24) | ((uint)b << 16) | ((uint)g << 8) | r;

    public async Task RefreshRepositoryAsync(CancellationToken cancellationToken)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("AetherGotchi/1.0");
        var cached = File.Exists(indexPath)
            ? JsonSerializer.Deserialize<RepositoryIndex>(await File.ReadAllTextAsync(indexPath, cancellationToken))
            : null;
        using var request = new HttpRequestMessage(HttpMethod.Get, RepositoryUrl);
        if (!string.IsNullOrEmpty(cached?.ETag)) request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue(cached.ETag));
        using var response = await http.SendAsync(request, cancellationToken);
        RepositoryIndex index;
        if (response.StatusCode == HttpStatusCode.NotModified && cached is not null) index = cached;
        else
        {
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var files = json.RootElement.EnumerateArray()
                .Where(item => item.GetProperty("type").GetString() == "file")
                .Select(item => new RepositoryDesign(item.GetProperty("name").GetString() ?? "",
                    item.GetProperty("download_url").GetString() ?? "",
                    item.GetProperty("sha").GetString()))
                .Where(item => Version(item.File) > 0)
                .ToArray();
            index = new RepositoryIndex(response.Headers.ETag?.ToString(), files);
            await File.WriteAllTextAsync(indexPath, JsonSerializer.Serialize(index), cancellationToken);
        }
        foreach (var item in index.Files)
        {
            if (Version(item.File) == 0 || Path.GetFileName(item.File) != item.File) continue;
            var path = Path.Combine(directory, item.File);
            if (File.Exists(path))
            {
                try
                {
                    var local = File.ReadAllBytes(path);
                    ReadMetadata(local);
                    var header = Encoding.ASCII.GetBytes($"blob {local.Length}\0");
                    if (item.Sha is null || Convert.ToHexStringLower(SHA1.HashData([.. header, .. local])) == item.Sha)
                        continue;
                }
                catch (InvalidDataException) { }
            }
            if (!Uri.TryCreate(item.Url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
                uri.Host is not ("raw.githubusercontent.com" or "github.com")) continue;
            using var download = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            download.EnsureSuccessStatusCode();
            if (download.Content.Headers.ContentLength > 2_000_000) continue;
            var data = await download.Content.ReadAsByteArrayAsync(cancellationToken);
            if (data.Length > 2_000_000) continue;
            try
            {
                ReadMetadata(data);
                using var preview = Image.Load<Rgba32>(data);
                await File.WriteAllBytesAsync(path, data, cancellationToken);
            }
            catch (InvalidDataException) { }
            catch (SixLabors.ImageSharp.UnknownImageFormatException) { }
        }
    }

    private static DesignMetadata ReadMetadata(byte[] png)
    {
        ReadOnlySpan<byte> sig = [137, 80, 78, 71, 13, 10, 26, 10];
        if (png.Length < 33 || !png.AsSpan(0, 8).SequenceEqual(sig)) throw new InvalidDataException("PNG");
        var previewWidth = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4));
        var previewHeight = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4));
        if (previewWidth < 1 || previewWidth > 130 || previewHeight < 1 || previewHeight > 150)
            throw new InvalidDataException("Size");
        for (var p = 8; p + 12 <= png.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(p, 4));
            if (length < 0 || p + 12L + length > png.Length) throw new InvalidDataException("Chunk");
            var chunk = png.AsSpan(p + 8, length);
            if (Encoding.ASCII.GetString(png, p + 4, 4) == "iTXt")
            {
                var keyEnd = chunk.IndexOf((byte)0);
                if (keyEnd == 12 && Encoding.ASCII.GetString(chunk[..keyEnd]) == "Aethergotchi" &&
                    chunk.Length > keyEnd + 5 && chunk[keyEnd + 1] == 0)
                {
                    var jsonStart = keyEnd + 3;
                    for (var i = 0; i < 2; i++)
                    {
                        var end = chunk[jsonStart..].IndexOf((byte)0);
                        if (end < 0) throw new InvalidDataException("iTXt");
                        jsonStart += end + 1;
                    }
                    using var doc = JsonDocument.Parse(chunk[jsonStart..].ToArray());
                    var root = doc.RootElement;
                    var version = root.GetProperty("version").GetInt32();
                    var width = root.GetProperty("width").GetInt32();
                    var height = root.GetProperty("height").GetInt32();
                    var legacy = width == 70 && height == 90;
                    if (version is not (2 or 3 or 4) || (!legacy && (width != 130 || height != 150)))
                        throw new InvalidDataException("Version");
                    var offset = legacy ? 30 : 0;
                    if (root.GetProperty("primary").GetString()?.StartsWith("data:image/png;base64,") != true)
                        throw new InvalidDataException("Primary texture");
                    var rows = root.GetProperty("rows");
                    if (rows.GetArrayLength() != height) throw new InvalidDataException("Mask");
                    var minX = width; var minY = height;
                    var bodyX = width; var bodyY = height; var bodyRight = -1; var bodyBottom = -1;
                    var hitMask = new bool[130 * 150];
                    for (var y = 0; y < height; y++)
                    {
                        if (rows[y].ValueKind == JsonValueKind.Null) continue;
                        var rowOffset = rows[y][0].GetInt32(); var text = rows[y][1].GetString() ?? "";
                        if (rowOffset < 0 || rowOffset + text.Length > width) throw new InvalidDataException("Mask row");
                        for (var i = 0; i < text.Length; i++) if (text[i] != '.')
                        { hitMask[(y + offset) * 130 + rowOffset + i + offset] = true;
                          bodyX = Math.Min(bodyX, rowOffset + i); bodyY = Math.Min(bodyY, y);
                          bodyRight = Math.Max(bodyRight, rowOffset + i); bodyBottom = Math.Max(bodyBottom, y); }
                        var x = text.IndexOf('R');
                        if (x >= 0) { minX = Math.Min(minX, rowOffset + x); minY = Math.Min(minY, y); }
                    }
                    if (minX + 34 > width || minY + 34 > height || bodyRight < bodyX)
                        throw new InvalidDataException("LCD mask");
                    var previewCropped = previewWidth == bodyRight - bodyX + 1 &&
                        previewHeight == bodyBottom - bodyY + 1 &&
                        (previewWidth != width || previewHeight != height);
                    if (!previewCropped && (previewWidth != width || previewHeight != height))
                        throw new InvalidDataException("Preview size");
                    var mask = new bool[34 * 34];
                    for (var y = 0; y < 34; y++)
                    {
                        var row = rows[minY + y];
                        if (row.ValueKind == JsonValueKind.Null) continue;
                        var maskOffset = row[0].GetInt32(); var text = row[1].GetString() ?? "";
                        for (var x = 0; x < 34; x++)
                        {
                            var index = minX + x - maskOffset;
                            mask[y * 34 + x] = index >= 0 && index < text.Length && text[index] == 'R';
                        }
                    }
                    var buttons = root.GetProperty("buttons").EnumerateArray()
                        .Select(b => new DesignButton(b.GetProperty("x").GetInt32() + offset,
                            b.GetProperty("y").GetInt32() + offset)).ToArray();
                    if (buttons.Length != 3) throw new InvalidDataException("Buttons");
                    byte[]? displayPng = null;
                    if (version >= 3 && root.TryGetProperty("displayTexture", out var field) &&
                        field.ValueKind == JsonValueKind.String)
                    {
                        var value = field.GetString()!;
                        if (!value.StartsWith("data:image/png;base64,") || value.Length > 200000)
                            throw new InvalidDataException("Display texture");
                        displayPng = Convert.FromBase64String(value[22..]);
                        if (displayPng.Length < 24 ||
                            BinaryPrimitives.ReadInt32BigEndian(displayPng.AsSpan(16, 4)) != 136 ||
                            BinaryPrimitives.ReadInt32BigEndian(displayPng.AsSpan(20, 4)) != 136)
                            throw new InvalidDataException("Display texture size");
                    }
                    byte[][]? buttonTextures = null;
                    if (root.TryGetProperty("buttonTextures", out var textureField) &&
                        textureField.ValueKind != JsonValueKind.Null)
                    {
                        if (textureField.ValueKind != JsonValueKind.Array ||
                            textureField.GetArrayLength() is < 1 or > 3)
                            throw new InvalidDataException("Button textures");
                        buttonTextures = textureField.EnumerateArray().Select(item =>
                        {
                            if (item.ValueKind == JsonValueKind.Null) return null!;
                            var value = item.GetString() ?? "";
                            if (!value.StartsWith("data:image/png;base64,") || value.Length > 200000)
                                throw new InvalidDataException("Button texture");
                            return Convert.FromBase64String(value[22..]);
                        }).ToArray();
                        if (buttonTextures[0] is null) throw new InvalidDataException("Button texture");
                    }
                    uint? inactive = null;
                    if (root.TryGetProperty("lcdInactive", out var inactiveField) &&
                        inactiveField.ValueKind == JsonValueKind.String)
                        inactive = ColorWithAlpha(inactiveField.GetString()!);
                    return new DesignMetadata(root.GetProperty("name").GetString() ?? "Design",
                        minX + offset, minY + offset, bodyX + offset, bodyY + offset,
                        bodyRight - bodyX + 1, bodyBottom - bodyY + 1, hitMask,
                        Color(root.GetProperty("lcdInk").GetString() ?? "#161616"), inactive,
                        Rgb(root.GetProperty("lcdBg").GetString() ?? "#b6c1aa"), mask, buttons, displayPng,
                        buttonTextures, previewCropped);
                }
            }
            p += 12 + length;
        }
        throw new InvalidDataException("Aethergotchi metadata missing");
    }

    private static uint Color(string hex) => 0xFF000000u | (uint)Convert.ToInt32(hex[1..], 16);
    private static uint ColorWithAlpha(string hex)
    {
        if (hex.Length is not (7 or 9) || hex[0] != '#' ||
            !uint.TryParse(hex.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out var value))
            throw new InvalidDataException("Inactive pixel color");
        return hex.Length == 7 ? 0xFF000000u | value : (value >> 8) | ((value & 0xFF) << 24);
    }
    private static RgbColor Rgb(string hex) => new(
        Convert.ToByte(hex.Substring(1, 2), 16), Convert.ToByte(hex.Substring(3, 2), 16),
        Convert.ToByte(hex.Substring(5, 2), 16));
    private sealed record RepositoryDesign(string File, string Url, string? Sha);
    private sealed record RepositoryIndex(string? ETag, RepositoryDesign[] Files);
}

public readonly record struct RgbColor(byte R, byte G, byte B);
public sealed record DesignButton(int X, int Y);
public sealed record DesignMetadata(string Name, int LcdX, int LcdY,
    int BodyX, int BodyY, int BodyWidth, int BodyHeight, bool[] HitMask,
    uint Ink, uint? InactiveInk,
    RgbColor Background, bool[] DisplayMask, DesignButton[] Buttons, byte[]? DisplayTexturePng,
    byte[][]? ButtonTextures, bool PreviewCropped = false);
public readonly record struct PixelRun(int X, int Y, int Length, uint Color);
public sealed record Design(string File, DesignMetadata Metadata, PixelRun[] Runs,
    Dictionary<int, PixelRun[]> DisplayRuns, bool[][] ButtonMasks);

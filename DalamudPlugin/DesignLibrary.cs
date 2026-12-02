using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using System.Text;
using System.Text.Json;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace AetherGotchi;

public sealed class DesignLibrary
{
    private const string RepositoryUrl = "https://api.github.com/repos/NeoGriever/AetherGotchiDesigns/contents/designs";
    private static readonly Regex VersionedName = new(@"^(.+)_v([1-9][0-9]*)\.png$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private readonly string directory;
    private readonly string indexPath;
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

    private static Design LoadDesign(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length > 2_000_000) throw new InvalidDataException("Design too large");
        var meta = ReadMetadata(bytes);
        using var preview = Image.Load<Rgba32>(bytes);
        if (preview.Width != 70 || preview.Height != 90) throw new InvalidDataException("Preview size");
        using var display = meta.DisplayTexturePng is null ? null : Image.Load<Rgba32>(meta.DisplayTexturePng);
        if (display is not null && (display.Width != 136 || display.Height != 136))
            throw new InvalidDataException("Display texture size");
        var displayRuns = Enumerable.Range(1, 5).ToDictionary(scale => scale,
            scale => BuildDisplayRuns(meta, display, scale));
        return new Design(Path.GetFileName(path), meta, BuildPreviewRuns(preview), displayRuns);
    }

    private static PixelRun[] BuildPreviewRuns(Image<Rgba32> image)
    {
        var runs = new List<PixelRun>();
        for (var y = 0; y < 90; y++) for (var x = 0; x < 70;)
        {
            var c = image[x, y];
            if (c.A == 0) { x++; continue; }
            var start = x++;
            while (x < 70 && image[x, y].Equals(c)) x++;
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
                    item.GetProperty("download_url").GetString() ?? ""))
                .Where(item => Version(item.File) > 0)
                .ToArray();
            index = new RepositoryIndex(response.Headers.ETag?.ToString(), files);
            await File.WriteAllTextAsync(indexPath, JsonSerializer.Serialize(index), cancellationToken);
        }
        foreach (var item in index.Files)
        {
            if (Version(item.File) == 0 || Path.GetFileName(item.File) != item.File) continue;
            var path = Path.Combine(directory, item.File);
            if (File.Exists(path)) continue;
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
                if (preview.Width != 70 || preview.Height != 90) continue;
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
        if (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)) != 70 ||
            BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)) != 90) throw new InvalidDataException("Size");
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
                    if (version is not (2 or 3) || root.GetProperty("width").GetInt32() != 70 ||
                        root.GetProperty("height").GetInt32() != 90) throw new InvalidDataException("Version");
                    if (root.GetProperty("primary").GetString()?.StartsWith("data:image/png;base64,") != true)
                        throw new InvalidDataException("Primary texture");
                    var rows = root.GetProperty("rows");
                    if (rows.GetArrayLength() != 90) throw new InvalidDataException("Mask");
                    var minX = 70; var minY = 90;
                    for (var y = 0; y < 90; y++)
                    {
                        if (rows[y].ValueKind == JsonValueKind.Null) continue;
                        var offset = rows[y][0].GetInt32(); var text = rows[y][1].GetString() ?? "";
                        var x = text.IndexOf('R');
                        if (x >= 0) { minX = Math.Min(minX, offset + x); minY = Math.Min(minY, y); }
                    }
                    if (minX > 36 || minY > 56) throw new InvalidDataException("LCD mask");
                    var mask = new bool[34 * 34];
                    for (var y = 0; y < 34; y++)
                    {
                        var row = rows[minY + y];
                        if (row.ValueKind == JsonValueKind.Null) continue;
                        var offset = row[0].GetInt32(); var text = row[1].GetString() ?? "";
                        for (var x = 0; x < 34; x++)
                        {
                            var index = minX + x - offset;
                            mask[y * 34 + x] = index >= 0 && index < text.Length && text[index] == 'R';
                        }
                    }
                    var buttons = root.GetProperty("buttons").EnumerateArray()
                        .Select(b => new DesignButton(b.GetProperty("x").GetInt32(), b.GetProperty("y").GetInt32())).ToArray();
                    if (buttons.Length != 3) throw new InvalidDataException("Buttons");
                    byte[]? displayPng = null;
                    if (version == 3 && root.TryGetProperty("displayTexture", out var field) &&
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
                    return new DesignMetadata(root.GetProperty("name").GetString() ?? "Design", minX, minY,
                        Color(root.GetProperty("lcdInk").GetString() ?? "#161616"),
                        Rgb(root.GetProperty("lcdBg").GetString() ?? "#b6c1aa"), mask, buttons, displayPng);
                }
            }
            p += 12 + length;
        }
        throw new InvalidDataException("Aethergotchi metadata missing");
    }

    private static uint Color(string hex) => 0xFF000000u | (uint)Convert.ToInt32(hex[1..], 16);
    private static RgbColor Rgb(string hex) => new(
        Convert.ToByte(hex.Substring(1, 2), 16), Convert.ToByte(hex.Substring(3, 2), 16),
        Convert.ToByte(hex.Substring(5, 2), 16));
    private sealed record RepositoryDesign(string File, string Url);
    private sealed record RepositoryIndex(string? ETag, RepositoryDesign[] Files);
}

public readonly record struct RgbColor(byte R, byte G, byte B);
public sealed record DesignButton(int X, int Y);
public sealed record DesignMetadata(string Name, int LcdX, int LcdY, uint Ink,
    RgbColor Background, bool[] DisplayMask, DesignButton[] Buttons, byte[]? DisplayTexturePng);
public readonly record struct PixelRun(int X, int Y, int Length, uint Color);
public sealed record Design(string File, DesignMetadata Metadata, PixelRun[] Runs,
    Dictionary<int, PixelRun[]> DisplayRuns);

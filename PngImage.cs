using System.Buffers.Binary;
using StbImageNext;
using StbImageNext.Encoders;

namespace AetherGotchi;

internal readonly record struct RgbaPixel(byte R, byte G, byte B, byte A);

internal sealed class PngImage
{
    private static ReadOnlySpan<byte> Signature => [137, 80, 78, 71, 13, 10, 26, 10];
    private readonly byte[] pixels;

    public int Width { get; }
    public int Height { get; }

    public PngImage(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        Width = width;
        Height = height;
        pixels = new byte[checked(width * height * 4)];
    }

    private PngImage(int width, int height, byte[] pixels)
    {
        Width = width;
        Height = height;
        this.pixels = pixels;
    }

    public RgbaPixel this[int x, int y]
    {
        get
        {
            var offset = PixelOffset(x, y);
            return new RgbaPixel(pixels[offset], pixels[offset + 1], pixels[offset + 2], pixels[offset + 3]);
        }
        set
        {
            var offset = PixelOffset(x, y);
            pixels[offset] = value.R;
            pixels[offset + 1] = value.G;
            pixels[offset + 2] = value.B;
            pixels[offset + 3] = value.A;
        }
    }

    private int PixelOffset(int x, int y)
    {
        if ((uint)x >= (uint)Width)
            throw new ArgumentOutOfRangeException(nameof(x));
        if ((uint)y >= (uint)Height)
            throw new ArgumentOutOfRangeException(nameof(y));
        return (y * Width + x) * 4;
    }

    public static PngImage Decode(byte[] png, int maxWidth, int maxHeight)
    {
        if (png.Length < 33 || !png.AsSpan(0, 8).SequenceEqual(Signature) ||
            BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(8, 4)) != 13 ||
            !png.AsSpan(12, 4).SequenceEqual("IHDR"u8))
            throw new InvalidDataException("Invalid PNG header");
        var width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4));
        if (width < 1 || height < 1 || width > maxWidth || height > maxHeight)
            throw new InvalidDataException("PNG dimensions exceed design limits");
        try
        {
            var image = ImageResult.FromMemory(png, ColorComponents.RedGreenBlueAlpha);
            if (image.Width != width || image.Height != height || image.Data.Length != width * height * 4)
                throw new InvalidDataException("Decoded PNG dimensions differ from header");
            return new PngImage(width, height, image.Data.ToArray());
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not InvalidDataException)
        {
            throw new InvalidDataException("PNG decoding failed", ex);
        }
    }

    public byte[] Encode()
    {
        using var stream = new MemoryStream();
        PngEncoder.EncodeToStream(stream, pixels, Width, Height, ColorComponents.RedGreenBlueAlpha);
        return stream.ToArray();
    }
}

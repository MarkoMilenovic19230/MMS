using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MmsImage.Core;

public sealed class ImageBuffer
{
    public ImageBuffer(int width, int height, byte[] pixels)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Dimenzije slike moraju biti pozitivne.");
        }

        if (pixels.Length != width * height * 3)
        {
            throw new ArgumentException("Duzina RGB piksel bafera ne odgovara dimenzijama.", nameof(pixels));
        }

        Width = width;
        Height = height;
        Pixels = pixels;
    }

    public int Width { get; }
    public int Height { get; }
    public byte[] Pixels { get; }

    public ImageBuffer Clone() => new(Width, Height, (byte[])Pixels.Clone());

    public static ImageBuffer FromBitmap(Bitmap source)
    {
        using var bitmap = new Bitmap(source.Width, source.Height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.DrawImage(source, 0, 0, source.Width, source.Height);
        }

        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var raw = new byte[Math.Abs(data.Stride) * bitmap.Height];
            Marshal.Copy(data.Scan0, raw, 0, raw.Length);
            var pixels = new byte[bitmap.Width * bitmap.Height * 3];

            for (var y = 0; y < bitmap.Height; y++)
            {
                var srcRow = y * data.Stride;
                var dstRow = y * bitmap.Width * 3;
                for (var x = 0; x < bitmap.Width; x++)
                {
                    var src = srcRow + x * 3;
                    var dst = dstRow + x * 3;
                    pixels[dst] = raw[src + 2];
                    pixels[dst + 1] = raw[src + 1];
                    pixels[dst + 2] = raw[src];
                }
            }

            return new ImageBuffer(bitmap.Width, bitmap.Height, pixels);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    public Bitmap ToBitmap()
    {
        var bitmap = new Bitmap(Width, Height, PixelFormat.Format24bppRgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        try
        {
            var raw = new byte[Math.Abs(data.Stride) * Height];
            for (var y = 0; y < Height; y++)
            {
                var srcRow = y * Width * 3;
                var dstRow = y * data.Stride;
                for (var x = 0; x < Width; x++)
                {
                    var src = srcRow + x * 3;
                    var dst = dstRow + x * 3;
                    raw[dst] = Pixels[src + 2];
                    raw[dst + 1] = Pixels[src + 1];
                    raw[dst + 2] = Pixels[src];
                }
            }

            Marshal.Copy(raw, 0, data.Scan0, raw.Length);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return bitmap;
    }
}

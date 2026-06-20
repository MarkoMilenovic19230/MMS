using System.Diagnostics;

namespace MmsImage.Core;

public static class ImageFilters
{
    public static FilterResult ApplyBatch(ImageBuffer image, IReadOnlyList<FilterRequest> filters)
    {
        var current = image.Clone();
        var timings = new List<FilterTiming>();

        foreach (var filter in filters)
        {
            var sw = Stopwatch.StartNew();
            current = Apply(current, filter);
            sw.Stop();
            timings.Add(new FilterTiming(filter.Name, sw.ElapsedMilliseconds));
        }

        return new FilterResult(current, timings);
    }

    public static ImageBuffer Apply(ImageBuffer image, FilterRequest filter) =>
        filter.Name.Trim().ToLowerInvariant() switch
        {
            FilterNames.Grayscale => Grayscale(image),
            FilterNames.Brightness => Brightness(image, (int)filter.Get("amount", 25)),
            FilterNames.Smooth => Smooth(image, Math.Max(1, (int)filter.Get("radius", 1))),
            FilterNames.EdgeHorizontal => Convolution(image, new[,] { { -1, -2, -1 }, { 0, 0, 0 }, { 1, 2, 1 } }, 1, 128),
            FilterNames.EdgeVertical => Convolution(image, new[,] { { -1, 0, 1 }, { -2, 0, 2 }, { -1, 0, 1 } }, 1, 128),
            FilterNames.FlipHorizontal => FlipHorizontal(image),
            FilterNames.FlipVertical => FlipVertical(image),
            FilterNames.Water => Water(image, filter.Get("amplitude", 5), filter.Get("wavelength", 32)),
            FilterNames.Stucki => Stucki(image),
            FilterNames.HistogramEqualizing => HistogramEqualizing(image),
            _ => throw new InvalidOperationException($"Unknown filter '{filter.Name}'.")
        };

    public static ImageBuffer Grayscale(ImageBuffer image)
    {
        var dst = new byte[image.Pixels.Length];
        for (var i = 0; i < image.Pixels.Length; i += 3)
        {
            var gray = ClampToByte(0.299 * image.Pixels[i] + 0.587 * image.Pixels[i + 1] + 0.114 * image.Pixels[i + 2]);
            dst[i] = dst[i + 1] = dst[i + 2] = gray;
        }

        return new ImageBuffer(image.Width, image.Height, dst);
    }

    public static ImageBuffer Brightness(ImageBuffer image, int amount)
    {
        var dst = new byte[image.Pixels.Length];
        for (var i = 0; i < image.Pixels.Length; i++)
        {
            dst[i] = ClampToByte(image.Pixels[i] + amount);
        }

        return new ImageBuffer(image.Width, image.Height, dst);
    }

    public static ImageBuffer Smooth(ImageBuffer image, int radius)
    {
        var dst = new byte[image.Pixels.Length];
        var size = radius * 2 + 1;
        var area = size * size;

        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var sumR = 0;
                var sumG = 0;
                var sumB = 0;
                for (var dy = -radius; dy <= radius; dy++)
                {
                    var sy = Clamp(y + dy, 0, image.Height - 1);
                    for (var dx = -radius; dx <= radius; dx++)
                    {
                        var sx = Clamp(x + dx, 0, image.Width - 1);
                        var si = (sy * image.Width + sx) * 3;
                        sumR += image.Pixels[si];
                        sumG += image.Pixels[si + 1];
                        sumB += image.Pixels[si + 2];
                    }
                }

                var di = (y * image.Width + x) * 3;
                dst[di] = (byte)(sumR / area);
                dst[di + 1] = (byte)(sumG / area);
                dst[di + 2] = (byte)(sumB / area);
            }
        }

        return new ImageBuffer(image.Width, image.Height, dst);
    }

    public static ImageBuffer Convolution(ImageBuffer image, int[,] kernel, int divisor, int offset)
    {
        var dst = new byte[image.Pixels.Length];
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var acc = new int[3];
                for (var ky = -1; ky <= 1; ky++)
                {
                    var sy = Clamp(y + ky, 0, image.Height - 1);
                    for (var kx = -1; kx <= 1; kx++)
                    {
                        var sx = Clamp(x + kx, 0, image.Width - 1);
                        var weight = kernel[ky + 1, kx + 1];
                        var si = (sy * image.Width + sx) * 3;
                        acc[0] += image.Pixels[si] * weight;
                        acc[1] += image.Pixels[si + 1] * weight;
                        acc[2] += image.Pixels[si + 2] * weight;
                    }
                }

                var di = (y * image.Width + x) * 3;
                dst[di] = ClampToByte(acc[0] / divisor + offset);
                dst[di + 1] = ClampToByte(acc[1] / divisor + offset);
                dst[di + 2] = ClampToByte(acc[2] / divisor + offset);
            }
        }

        return new ImageBuffer(image.Width, image.Height, dst);
    }

    public static ImageBuffer FlipHorizontal(ImageBuffer image)
    {
        var dst = new byte[image.Pixels.Length];
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                CopyPixel(image.Pixels, dst, image.Width, x, y, image.Width - 1 - x, y);
            }
        }

        return new ImageBuffer(image.Width, image.Height, dst);
    }

    public static ImageBuffer FlipVertical(ImageBuffer image)
    {
        var dst = new byte[image.Pixels.Length];
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                CopyPixel(image.Pixels, dst, image.Width, x, y, x, image.Height - 1 - y);
            }
        }

        return new ImageBuffer(image.Width, image.Height, dst);
    }

    public static ImageBuffer Water(ImageBuffer image, double amplitude, double wavelength)
    {
        var dst = new byte[image.Pixels.Length];
        var cx = image.Width / 2.0;
        var cy = image.Height / 2.0;
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var dx = x - cx;
                var dy = y - cy;
                var distance = Math.Sqrt(dx * dx + dy * dy);
                var shift = Math.Sin(distance / Math.Max(1, wavelength)) * amplitude;
                var sx = Clamp((int)Math.Round(x + dx / Math.Max(1, distance) * shift), 0, image.Width - 1);
                var sy = Clamp((int)Math.Round(y + dy / Math.Max(1, distance) * shift), 0, image.Height - 1);
                CopyPixel(image.Pixels, dst, image.Width, sx, sy, x, y);
            }
        }

        return new ImageBuffer(image.Width, image.Height, dst);
    }

    public static ImageBuffer Stucki(ImageBuffer image)
    {
        var gray = Grayscale(image);
        var work = gray.Pixels.Select(b => (double)b).ToArray();
        var weights = new (int dx, int dy, int weight)[]
        {
            (1, 0, 8), (2, 0, 4),
            (-2, 1, 2), (-1, 1, 4), (0, 1, 8), (1, 1, 4), (2, 1, 2),
            (-2, 2, 1), (-1, 2, 2), (0, 2, 4), (1, 2, 2), (2, 2, 1)
        };

        for (var y = 0; y < gray.Height; y++)
        {
            for (var x = 0; x < gray.Width; x++)
            {
                var idx = (y * gray.Width + x) * 3;
                var oldValue = work[idx];
                var newValue = oldValue < 128 ? 0 : 255;
                var error = oldValue - newValue;
                work[idx] = work[idx + 1] = work[idx + 2] = newValue;

                foreach (var (dx, dy, weight) in weights)
                {
                    var nx = x + dx;
                    var ny = y + dy;
                    if (nx < 0 || nx >= gray.Width || ny < 0 || ny >= gray.Height)
                    {
                        continue;
                    }

                    var ni = (ny * gray.Width + nx) * 3;
                    var delta = error * weight / 42.0;
                    work[ni] += delta;
                    work[ni + 1] += delta;
                    work[ni + 2] += delta;
                }
            }
        }

        var dst = new byte[gray.Pixels.Length];
        for (var i = 0; i < dst.Length; i++)
        {
            dst[i] = ClampToByte(work[i]);
        }

        return new ImageBuffer(gray.Width, gray.Height, dst);
    }

    public static ImageBuffer HistogramEqualizing(ImageBuffer image)
    {
        var gray = Grayscale(image);
        var histogram = new int[256];
        for (var i = 0; i < gray.Pixels.Length; i += 3)
        {
            histogram[gray.Pixels[i]]++;
        }

        var cdf = new int[256];
        cdf[0] = histogram[0];
        for (var i = 1; i < cdf.Length; i++)
        {
            cdf[i] = cdf[i - 1] + histogram[i];
        }

        var cdfMin = cdf.First(v => v > 0);
        var total = gray.Width * gray.Height;
        var dst = new byte[gray.Pixels.Length];
        for (var i = 0; i < gray.Pixels.Length; i += 3)
        {
            var value = gray.Pixels[i];
            var equalized = ClampToByte((cdf[value] - cdfMin) * 255.0 / Math.Max(1, total - cdfMin));
            dst[i] = dst[i + 1] = dst[i + 2] = equalized;
        }

        return new ImageBuffer(gray.Width, gray.Height, dst);
    }

    private static void CopyPixel(byte[] src, byte[] dst, int width, int sx, int sy, int dx, int dy)
    {
        var si = (sy * width + sx) * 3;
        var di = (dy * width + dx) * 3;
        dst[di] = src[si];
        dst[di + 1] = src[si + 1];
        dst[di + 2] = src[si + 2];
    }

    private static int Clamp(int value, int min, int max) => Math.Min(max, Math.Max(min, value));

    private static byte ClampToByte(double value) => (byte)Math.Min(255, Math.Max(0, (int)Math.Round(value)));
}

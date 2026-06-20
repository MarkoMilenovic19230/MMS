using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace MmsImage.Core;

public sealed record MsiMetadata(string Author, DateTime CreatedUtc, string Description);

public enum MsiColorSpace : byte
{
    Linear = 0,
    Rgb    = 1,
    YCbCr  = 2,
    Hsv    = 3
}

public enum MsiCompression : byte
{
    None                 = 0,
    ShannonFano          = 1,
    Huffman              = 2,
    Downsampling420Mpeg1 = 3,
    Downsampling420Mpeg2 = 4
}

public static class MsiCodec
{
    public const int HeaderLength = 28;
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("MSI0");


    public static byte[] Encode(
        ImageBuffer image,
        MsiMetadata? metadata = null,
        bool compressed = true,
        MsiColorSpace colorSpace = MsiColorSpace.Rgb,
        MsiCompression? compression = null)
    {
        metadata    ??= new MsiMetadata(Environment.UserName, DateTime.UtcNow, "MMS project image");
        compression ??= compressed ? MsiCompression.ShannonFano : MsiCompression.None;

        if (compression is MsiCompression.Downsampling420Mpeg1 or MsiCompression.Downsampling420Mpeg2)
            colorSpace = MsiColorSpace.YCbCr;

        var channels   = colorSpace == MsiColorSpace.Linear ? (byte)1 : (byte)3;
        var rawPixels  = EncodePixels(image, colorSpace);
        var metaBytes  = JsonSerializer.SerializeToUtf8Bytes(metadata);

        var pixelBytes = compression.Value switch
        {
            MsiCompression.None                 => rawPixels,
            MsiCompression.ShannonFano          => ShannonFanoCompress(rawPixels),
            MsiCompression.Huffman              => HuffmanCompress(rawPixels),
            MsiCompression.Downsampling420Mpeg1 => EncodeMpeg1Downsampled(image),
            MsiCompression.Downsampling420Mpeg2 => EncodeMpeg2Downsampled(image),
            _ => throw new InvalidOperationException("Unsupported MSI compression.")
        };

        var bodyLength = HeaderLength + metaBytes.Length + pixelBytes.Length;
        var file       = new byte[bodyLength + 4];

        Magic.CopyTo(file, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(4),  1);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(6),  HeaderLength);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(8),  (uint)image.Width);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(12), (uint)image.Height);
        file[16] = channels;
        file[17] = (byte)colorSpace;
        file[18] = (byte)compression.Value;
        file[19] = 0; // reserved
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(20), (uint)metaBytes.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(24), (uint)pixelBytes.Length);

        metaBytes.CopyTo(file.AsSpan(HeaderLength));
        pixelBytes.CopyTo(file.AsSpan(HeaderLength + metaBytes.Length));

        var crc = Crc32.Compute(file.AsSpan(0, bodyLength));
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(bodyLength), crc);
        return file;
    }


    public static ImageBuffer Decode(ReadOnlySpan<byte> file)
    {
        if (file.Length < HeaderLength + 4)
            throw new InvalidDataException("MSI file is too small.");

        if (!file[..4].SequenceEqual(Magic))
            throw new InvalidDataException("MSI magic value is invalid.");

        var expectedCrc = BinaryPrimitives.ReadUInt32LittleEndian(file[^4..]);
        var actualCrc   = Crc32.Compute(file[..^4]);
        if (expectedCrc != actualCrc)
            throw new InvalidDataException("MSI CRC32 validation failed.");

        var version   = BinaryPrimitives.ReadUInt16LittleEndian(file.Slice(4, 2));
        var headerLen = BinaryPrimitives.ReadUInt16LittleEndian(file.Slice(6, 2));
        if (version != 1 || headerLen < HeaderLength)
            throw new InvalidDataException("Unsupported MSI version or header length.");

        var width       = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(file.Slice(8,  4)));
        var height      = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(file.Slice(12, 4)));
        var channels    = file[16];
        var colorspace  = file[17];
        var compression = file[18];
        var metaLen     = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(file.Slice(20, 4)));
        var pixelLen    = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(file.Slice(24, 4)));

        if (channels is not 1 and not 3)
            throw new InvalidDataException("MSI supports 1 or 3 channels.");

        if ((channels == 1 && colorspace != (byte)MsiColorSpace.Linear) ||
            (channels == 3 && colorspace is not (byte)MsiColorSpace.Rgb
                                         and not (byte)MsiColorSpace.YCbCr
                                         and not (byte)MsiColorSpace.Hsv))
            throw new InvalidDataException("Unsupported MSI channel/colorspace combination.");

        if (compression is (byte)MsiCompression.Downsampling420Mpeg1
                        or (byte)MsiCompression.Downsampling420Mpeg2
            && (channels != 3 || colorspace != (byte)MsiColorSpace.YCbCr))
            throw new InvalidDataException("MSI 4:2:0 compression requires 3-channel YCbCr data.");

        if (headerLen + metaLen + pixelLen + 4 != file.Length)
            throw new InvalidDataException("MSI segment lengths do not match file size.");

        var pixelStart    = headerLen + metaLen;
        var encodedPixels = file.Slice(pixelStart, pixelLen).ToArray();

        var pixels = compression switch
        {
            0 => encodedPixels,
            1 => ShannonFanoDecompress(encodedPixels),
            2 => HuffmanDecompress(encodedPixels),
            3 => DecodeMpeg1Downsampled(encodedPixels, width, height),
            4 => DecodeMpeg2Downsampled(encodedPixels, width, height),
            _ => throw new InvalidDataException($"Unsupported MSI compression value {compression}.")
        };

        bool isDownsampled = compression is (byte)MsiCompression.Downsampling420Mpeg1
                                         or (byte)MsiCompression.Downsampling420Mpeg2;

        var expectedLength = isDownsampled ? width * height * 3 : width * height * channels;
        if (pixels.Length != expectedLength)
            throw new InvalidDataException("Decoded MSI pixel length does not match dimensions.");

        if (isDownsampled)
            return new ImageBuffer(width, height, pixels);

        return new ImageBuffer(width, height, DecodePixels(pixels, width, height, (MsiColorSpace)colorspace));
    }


    private static byte[] EncodePixels(ImageBuffer image, MsiColorSpace colorSpace) =>
        colorSpace switch
        {
            MsiColorSpace.Linear => EncodeGrayscale(image),
            MsiColorSpace.Rgb    => image.Pixels,
            MsiColorSpace.YCbCr  => EncodeYCbCr(image),
            MsiColorSpace.Hsv    => EncodeHsv(image),
            _ => throw new InvalidOperationException("Unsupported MSI colorspace.")
        };

    private static byte[] DecodePixels(byte[] pixels, int width, int height, MsiColorSpace colorSpace) =>
        colorSpace switch
        {
            MsiColorSpace.Linear => DecodeGrayscale(pixels, width, height),
            MsiColorSpace.Rgb    => pixels,
            MsiColorSpace.YCbCr  => DecodeYCbCr(pixels),
            MsiColorSpace.Hsv    => DecodeHsv(pixels),
            _ => throw new InvalidDataException("Unsupported MSI colorspace.")
        };


    private static byte[] EncodeGrayscale(ImageBuffer image)
    {
        var output = new byte[image.Width * image.Height];
        for (var i = 0; i < output.Length; i++)
        {
            var src = i * 3;
            output[i] = ClampToByte(0.299 * image.Pixels[src] +
                                    0.587 * image.Pixels[src + 1] +
                                    0.114 * image.Pixels[src + 2]);
        }
        return output;
    }

    private static byte[] DecodeGrayscale(byte[] pixels, int width, int height)
    {
        var output = new byte[width * height * 3];
        for (var i = 0; i < pixels.Length; i++)
        {
            var dst = i * 3;
            output[dst] = output[dst + 1] = output[dst + 2] = pixels[i];
        }
        return output;
    }


    private static byte[] EncodeYCbCr(ImageBuffer image)
    {
        var output = new byte[image.Pixels.Length];
        for (var i = 0; i < image.Pixels.Length; i += 3)
        {
            var (y, cb, cr) = RgbToYCbCr(image.Pixels[i], image.Pixels[i + 1], image.Pixels[i + 2]);
            output[i] = y; output[i + 1] = cb; output[i + 2] = cr;
        }
        return output;
    }

    private static byte[] DecodeYCbCr(byte[] pixels)
    {
        var output = new byte[pixels.Length];
        for (var i = 0; i < pixels.Length; i += 3)
        {
            var (r, g, b) = YCbCrToRgb(pixels[i], pixels[i + 1], pixels[i + 2]);
            output[i] = r; output[i + 1] = g; output[i + 2] = b;
        }
        return output;
    }

    private static byte[] EncodeHsv(ImageBuffer image)
    {
        var output = new byte[image.Pixels.Length];
        for (var i = 0; i < image.Pixels.Length; i += 3)
        {
            var (h, s, v) = RgbToHsv(image.Pixels[i], image.Pixels[i + 1], image.Pixels[i + 2]);
            output[i] = h; output[i + 1] = s; output[i + 2] = v;
        }
        return output;
    }

    private static byte[] DecodeHsv(byte[] pixels)
    {
        var output = new byte[pixels.Length];
        for (var i = 0; i < pixels.Length; i += 3)
        {
            var (r, g, b) = HsvToRgb(pixels[i], pixels[i + 1], pixels[i + 2]);
            output[i] = r; output[i + 1] = g; output[i + 2] = b;
        }
        return output;
    }

    private static (byte H, byte S, byte V) RgbToHsv(byte rb, byte gb, byte bb)
    {
        var r = rb / 255.0; var g = gb / 255.0; var b = bb / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;

        double h = 0;
        if (delta > 0)
        {
            if (max == r)      h = 60 * (((g - b) / delta) % 6);
            else if (max == g) h = 60 * (((b - r) / delta) + 2);
            else               h = 60 * (((r - g) / delta) + 4);
        }
        if (h < 0) h += 360;

        var s = max == 0 ? 0 : delta / max;
        return (ClampToByte(h / 360.0 * 255), ClampToByte(s * 255), ClampToByte(max * 255));
    }

    private static (byte R, byte G, byte B) HsvToRgb(byte hb, byte sb, byte vb)
    {
        var h = hb / 255.0 * 360.0;
        var s = sb / 255.0;
        var v = vb / 255.0;

        var c  = v * s;
        var x  = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
        var m  = v - c;

        double r, g, b;
        if      (h < 60)  { r = c; g = x; b = 0; }
        else if (h < 120) { r = x; g = c; b = 0; }
        else if (h < 180) { r = 0; g = c; b = x; }
        else if (h < 240) { r = 0; g = x; b = c; }
        else if (h < 300) { r = x; g = 0; b = c; }
        else              { r = c; g = 0; b = x; }

        return (ClampToByte((r + m) * 255), ClampToByte((g + m) * 255), ClampToByte((b + m) * 255));
    }


    private static byte[] EncodeMpeg1Downsampled(ImageBuffer image)
    {
        var chromaW = (image.Width  + 1) / 2;
        var chromaH = (image.Height + 1) / 2;
        var yPlane  = new byte[image.Width * image.Height];
        var cbPlane = new byte[chromaW * chromaH];
        var crPlane = new byte[chromaW * chromaH];

        for (var y = 0; y < image.Height; y++)
            for (var x = 0; x < image.Width; x++)
            {
                var src = (y * image.Width + x) * 3;
                yPlane[y * image.Width + x] =
                    RgbToYCbCr(image.Pixels[src], image.Pixels[src + 1], image.Pixels[src + 2]).Y;
            }

       
        for (var by = 0; by < chromaH; by++)
            for (var bx = 0; bx < chromaW; bx++)
            {
                var sumCb = 0; var sumCr = 0; var count = 0;
                for (var dy = 0; dy < 2; dy++)
                {
                    var py = by * 2 + dy; if (py >= image.Height) continue;
                    for (var dx = 0; dx < 2; dx++)
                    {
                        var px = bx * 2 + dx; if (px >= image.Width) continue;
                        var src = (py * image.Width + px) * 3;
                        var (_, cb, cr) = RgbToYCbCr(image.Pixels[src], image.Pixels[src + 1], image.Pixels[src + 2]);
                        sumCb += cb; sumCr += cr; count++;
                    }
                }
                cbPlane[by * chromaW + bx] = (byte)(sumCb / count);
                crPlane[by * chromaW + bx] = (byte)(sumCr / count);
            }

        var output = new byte[yPlane.Length + cbPlane.Length + crPlane.Length];
        yPlane.CopyTo(output, 0);
        cbPlane.CopyTo(output, yPlane.Length);
        crPlane.CopyTo(output, yPlane.Length + cbPlane.Length);
        return output;
    }

    private static byte[] DecodeMpeg1Downsampled(byte[] pixels, int width, int height)
    {
        var chromaW = (width + 1) / 2;
        var chromaH = (height + 1) / 2;
        var yLen    = width * height;
        var cLen    = chromaW * chromaH;
        if (pixels.Length != yLen + cLen * 2)
            throw new InvalidDataException("MSI MPEG-1 4:2:0 payload length mismatch.");

        var output   = new byte[width * height * 3];
        var cbOffset = yLen;
        var crOffset = yLen + cLen;
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var ci = (y / 2) * chromaW + x / 2;
                var (r, g, b) = YCbCrToRgb(pixels[y * width + x], pixels[cbOffset + ci], pixels[crOffset + ci]);
                var dst = (y * width + x) * 3;
                output[dst] = r; output[dst + 1] = g; output[dst + 2] = b;
            }
        return output;
    }


    private static byte[] EncodeMpeg2Downsampled(ImageBuffer image)
    {
        var chromaW = (image.Width  + 1) / 2;
        var chromaH = (image.Height + 1) / 2;
        var yPlane  = new byte[image.Width * image.Height];
        var cbPlane = new byte[chromaW * chromaH];
        var crPlane = new byte[chromaW * chromaH];

        for (var y = 0; y < image.Height; y++)
            for (var x = 0; x < image.Width; x++)
            {
                var src = (y * image.Width + x) * 3;
                yPlane[y * image.Width + x] =
                    RgbToYCbCr(image.Pixels[src], image.Pixels[src + 1], image.Pixels[src + 2]).Y;
            }


        for (var by = 0; by < chromaH; by++)
            for (var bx = 0; bx < chromaW; bx++)
            {
                var px = Math.Min(bx * 2, image.Width  - 1);
                var py = Math.Min(by * 2, image.Height - 1);
                var src = (py * image.Width + px) * 3;
                var (_, cb, cr) = RgbToYCbCr(image.Pixels[src], image.Pixels[src + 1], image.Pixels[src + 2]);
                cbPlane[by * chromaW + bx] = cb;
                crPlane[by * chromaW + bx] = cr;
            }

        var output = new byte[yPlane.Length + cbPlane.Length + crPlane.Length];
        yPlane.CopyTo(output, 0);
        cbPlane.CopyTo(output, yPlane.Length);
        crPlane.CopyTo(output, yPlane.Length + cbPlane.Length);
        return output;
    }

    private static byte[] DecodeMpeg2Downsampled(byte[] pixels, int width, int height)
    {
        var chromaW = (width + 1) / 2;
        var chromaH = (height + 1) / 2;
        var yLen    = width * height;
        var cLen    = chromaW * chromaH;
        if (pixels.Length != yLen + cLen * 2)
            throw new InvalidDataException("MSI MPEG-2 4:2:0 payload length mismatch.");

        var output   = new byte[width * height * 3];
        var cbOffset = yLen;
        var crOffset = yLen + cLen;
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var ci = (y / 2) * chromaW + x / 2;
                var (r, g, b) = YCbCrToRgb(pixels[y * width + x], pixels[cbOffset + ci], pixels[crOffset + ci]);
                var dst = (y * width + x) * 3;
                output[dst] = r; output[dst + 1] = g; output[dst + 2] = b;
            }
        return output;
    }



    private static (byte Y, byte Cb, byte Cr) RgbToYCbCr(byte r, byte g, byte b)
    {
        var y  =  0.299    * r + 0.587    * g + 0.114    * b;
        var cb = 128 - 0.168736 * r - 0.331264 * g + 0.5      * b;
        var cr = 128 + 0.5      * r - 0.418688 * g - 0.081312 * b;
        return (ClampToByte(y), ClampToByte(cb), ClampToByte(cr));
    }

    private static (byte R, byte G, byte B) YCbCrToRgb(byte y, byte cb, byte cr)
    {
        var ccb = cb - 128.0; var ccr = cr - 128.0;
        return (ClampToByte(y + 1.402 * ccr),
                ClampToByte(y - 0.344136 * ccb - 0.714136 * ccr),
                ClampToByte(y + 1.772 * ccb));
    }



    private static byte[] ShannonFanoCompress(byte[] pixels)
    {
        var frequencies = new int[256];
        foreach (var v in pixels) frequencies[v]++;

        var symbols = frequencies
            .Select((f, s) => new FreqSymbol((byte)s, f))
            .Where(s => s.Frequency > 0)
            .OrderByDescending(s => s.Frequency).ThenBy(s => s.Symbol)
            .ToArray();

        var codes = new string[256];
        ShannonFanoBuildCodes(symbols, 0, symbols.Length - 1, string.Empty, codes);
        return PackBitstream(pixels, codes, symbols, isHuffman: false);
    }

    private static byte[] ShannonFanoDecompress(byte[] data)
    {
        using var input  = new MemoryStream(data);
        using var reader = new BinaryReader(input, Encoding.UTF8, leaveOpen: true);
        var length = reader.ReadInt32();
        var count  = reader.ReadUInt16();
        var symbols = new FreqSymbol[count];
        for (var i = 0; i < count; i++)
            symbols[i] = new FreqSymbol(reader.ReadByte(), reader.ReadInt32());
        symbols = symbols.OrderByDescending(s => s.Frequency).ThenBy(s => s.Symbol).ToArray();

        var codes = new string[256];
        ShannonFanoBuildCodes(symbols, 0, symbols.Length - 1, string.Empty, codes);
        return UnpackBitstream(reader, length, codes);
    }

    private static void ShannonFanoBuildCodes(FreqSymbol[] symbols, int start, int end, string prefix, string[] codes)
    {
        if (symbols.Length == 0) return;
        if (start == end) { codes[symbols[start].Symbol] = prefix.Length == 0 ? "0" : prefix; return; }

        var total = 0;
        for (var i = start; i <= end; i++) total += symbols[i].Frequency;
        var half = total / 2.0;
        var running = 0; var split = start; var best = double.MaxValue;
        for (var i = start; i < end; i++)
        {
            running += symbols[i].Frequency;
            var diff = Math.Abs(half - running);
            if (diff < best) { best = diff; split = i; }
        }
        ShannonFanoBuildCodes(symbols, start,     split, prefix + "0", codes);
        ShannonFanoBuildCodes(symbols, split + 1, end,   prefix + "1", codes);
    }



    private static byte[] HuffmanCompress(byte[] pixels)
    {
        var freq = new int[256];
        foreach (var v in pixels) freq[v]++;

        var symbols = freq
            .Select((f, s) => new FreqSymbol((byte)s, f))
            .Where(s => s.Frequency > 0)
            .OrderByDescending(s => s.Frequency).ThenBy(s => s.Symbol)
            .ToArray();

    
        var nodes = new List<HuffNode>(symbols.Select(s => new HuffNode(s.Symbol, s.Frequency, null, null)));
        while (nodes.Count > 1)
        {
            nodes.Sort((a, b) => a.Freq != b.Freq ? a.Freq.CompareTo(b.Freq) : a.Symbol.CompareTo(b.Symbol));
            var left  = nodes[0]; nodes.RemoveAt(0);
            var right = nodes[0]; nodes.RemoveAt(0);
            nodes.Add(new HuffNode(left.Symbol, left.Freq + right.Freq, left, right));
        }

        var codes = new string[256];
        if (nodes.Count == 1)
            HuffmanBuildCodes(nodes[0], string.Empty, codes);

        return PackBitstream(pixels, codes, symbols, isHuffman: true);
    }

    private static byte[] HuffmanDecompress(byte[] data)
    {
        using var input  = new MemoryStream(data);
        using var reader = new BinaryReader(input, Encoding.UTF8, leaveOpen: true);
        var length = reader.ReadInt32();
        var count  = reader.ReadUInt16();
        var symbols = new FreqSymbol[count];
        for (var i = 0; i < count; i++)
            symbols[i] = new FreqSymbol(reader.ReadByte(), reader.ReadInt32());

        var nodes = new List<HuffNode>(symbols.Select(s => new HuffNode(s.Symbol, s.Frequency, null, null)));
        while (nodes.Count > 1)
        {
            nodes.Sort((a, b) => a.Freq != b.Freq ? a.Freq.CompareTo(b.Freq) : a.Symbol.CompareTo(b.Symbol));
            var left  = nodes[0]; nodes.RemoveAt(0);
            var right = nodes[0]; nodes.RemoveAt(0);
            nodes.Add(new HuffNode(left.Symbol, left.Freq + right.Freq, left, right));
        }

        var codes = new string[256];
        if (nodes.Count == 1)
            HuffmanBuildCodes(nodes[0], string.Empty, codes);

        return UnpackBitstream(reader, length, codes);
    }

    private static void HuffmanBuildCodes(HuffNode node, string prefix, string[] codes)
    {
        if (node.Left is null && node.Right is null)
        {
            codes[node.Symbol] = prefix.Length == 0 ? "0" : prefix;
            return;
        }
        if (node.Left  is not null) HuffmanBuildCodes(node.Left,  prefix + "0", codes);
        if (node.Right is not null) HuffmanBuildCodes(node.Right, prefix + "1", codes);
    }

   

    private static byte[] PackBitstream(byte[] pixels, string[] codes, FreqSymbol[] symbols, bool isHuffman)
    {
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);

        writer.Write(pixels.Length);
        writer.Write((ushort)symbols.Length);
        foreach (var s in symbols) { writer.Write(s.Symbol); writer.Write(s.Frequency); }

        int current = 0, bitCount = 0;
        foreach (var value in pixels)
        {
            var code = codes[value];
            foreach (var bit in code)
            {
                current = (current << 1) | (bit == '1' ? 1 : 0);
                if (++bitCount == 8) { writer.Write((byte)current); current = 0; bitCount = 0; }
            }
        }
        if (bitCount > 0) writer.Write((byte)(current << (8 - bitCount)));
        return output.ToArray();
    }

    private static byte[] UnpackBitstream(BinaryReader reader, int length, string[] codes)
    {
        var lookup = codes
            .Select((code, sym) => (code, sym: (byte)sym))
            .Where(x => !string.IsNullOrEmpty(x.code))
            .ToDictionary(x => x.code, x => x.sym);

        var output      = new byte[length];
        var outputIndex = 0;
        var currentBits = new System.Text.StringBuilder();

        while (outputIndex < output.Length && reader.BaseStream.Position < reader.BaseStream.Length)
        {
            var value = reader.ReadByte();
            for (var bit = 7; bit >= 0 && outputIndex < output.Length; bit--)
            {
                currentBits.Append(((value >> bit) & 1) == 1 ? '1' : '0');
                if (lookup.TryGetValue(currentBits.ToString(), out var sym))
                {
                    output[outputIndex++] = sym;
                    currentBits.Clear();
                }
            }
        }

        if (outputIndex != output.Length)
            throw new InvalidDataException("Compressed payload ended before all pixels were decoded.");

        return output;
    }

  

    private static byte ClampToByte(double value) =>
        (byte)Math.Min(255, Math.Max(0, (int)Math.Round(value)));

    private readonly record struct FreqSymbol(byte Symbol, int Frequency);

    private sealed record HuffNode(byte Symbol, int Freq, HuffNode? Left, HuffNode? Right);
}

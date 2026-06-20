using System.Reflection;
using MmsImage.Client;
using MmsImage.Core;

var tests = new (string Name, Action Test)[]
{

    ("grayscale creates equal channels",           GrayscaleCreatesEqualChannels),
    ("brightness increases values",                BrightnessIncreasesValues),
    ("brightness clamps values",                   BrightnessClampsValues),
    ("smooth preserves dimensions",                SmoothPreservesDimensions),
 
    ("flip horizontal swaps columns",              FlipHorizontalSwapsColumns),
    ("flip vertical swaps rows",                   FlipVerticalSwapsRows),
    ("edge horizontal preserves dimensions",       EdgeHorizontalPreservesDimensions),
    ("water preserves dimensions",                 WaterPreservesDimensions),

    ("stucki creates binary grayscale",            StuckiCreatesBinaryGrayscale),
    ("histogram equalizing preserves dimensions",  HistogramPreservesDimensions),
    ("batch applies filters in order",             BatchAppliesFiltersInOrder),

    ("msi roundtrip none compression",             MsiRoundtripNone),
    ("msi roundtrip shannon-fano",                 MsiRoundtripShannonFano),
    ("msi roundtrip huffman",                      MsiRoundtripHuffman),
    ("msi crc rejects corruption",                 MsiCrcRejectsCorruption),
    ("msi grayscale channel decodes to rgb",       MsiGrayscaleChannelDecodesToRgbGrayscale),
    ("msi ycbcr roundtrip is close",               MsiYCbCrRoundtripIsClose),
    ("msi hsv roundtrip is close",                 MsiHsvRoundtripIsClose),
    ("msi mpeg1 420 decodes dimensions",           MsiMpeg1DownsamplingDecodesDimensions),
    ("msi mpeg2 420 decodes dimensions",           MsiMpeg2DownsamplingDecodesDimensions),
    ("msi fuzz does not throw unhandled",          MsiFuzzDoesNotThrowUnhandled),

    ("ui loads all filter choices",                UiLoadsAllFilterChoices),
    ("ui selects grayscale by default",            UiSelectsGrayscaleByDefault),
    ("ui disables image actions before load",      UiDisablesImageActionsBeforeLoad),
    ("ui enables parameter input for brightness",  UiEnablesParameterInputForBrightness),
    ("ui exposes expected zoom range",             UiExposesExpectedZoomRange),
};

var failed = 0;
foreach (var (name, test) in tests)
{
    try   { test(); Console.WriteLine($"PASS  {name}"); }
    catch (Exception ex) { failed++; Console.WriteLine($"FAIL  {name}: {ex.Message}"); }
}

Console.WriteLine();
Console.WriteLine(failed == 0 ? $"All {tests.Length} tests passed." : $"{failed}/{tests.Length} tests FAILED.");
if (failed > 0) Environment.Exit(1);



static ImageBuffer Sample() => new(3, 2,
[
    10, 20, 30,  40, 50, 60,  70, 80, 90,
    100, 110, 120,  130, 140, 150,  240, 250, 255
]);

static void GrayscaleCreatesEqualChannels()
{
    var r = ImageFilters.Grayscale(Sample());
    for (var i = 0; i < r.Pixels.Length; i += 3)
        Assert(r.Pixels[i] == r.Pixels[i + 1] && r.Pixels[i] == r.Pixels[i + 2]);
}

static void BrightnessIncreasesValues()
{
    var r = ImageFilters.Brightness(Sample(), 10);
    Assert(r.Pixels[0] == 20);
}

static void BrightnessClampsValues()
{
    var r = ImageFilters.Brightness(Sample(), 50);
    Assert(r.Pixels[^1] == 255);
}


static void SmoothPreservesDimensions()
{
    var r = ImageFilters.Smooth(Sample(), 1);
    Assert(r.Width == 3 && r.Height == 2);
}


static void FlipHorizontalSwapsColumns()
{
    var r = ImageFilters.FlipHorizontal(Sample());
    Assert(r.Pixels[0] == 70 && r.Pixels[6] == 10);
}

static void FlipVerticalSwapsRows()
{
    var r = ImageFilters.FlipVertical(Sample());
    Assert(r.Pixels[0] == 100 && r.Pixels[9] == 10);
}

static void EdgeHorizontalPreservesDimensions()
{
    var r = ImageFilters.Apply(Sample(), new FilterRequest(FilterNames.EdgeHorizontal));
    Assert(r.Width == 3 && r.Height == 2);
}

static void WaterPreservesDimensions()
{
    var r = ImageFilters.Water(Sample(), 2, 10);
    Assert(r.Width == 3 && r.Height == 2);
}




static void StuckiCreatesBinaryGrayscale()
{
    var r = ImageFilters.Stucki(Sample());
    for (var i = 0; i < r.Pixels.Length; i += 3)
    {
        Assert(r.Pixels[i] is 0 or 255);
        Assert(r.Pixels[i] == r.Pixels[i + 1] && r.Pixels[i] == r.Pixels[i + 2]);
    }
}

static void HistogramPreservesDimensions()
{
    var r = ImageFilters.HistogramEqualizing(Sample());
    Assert(r.Width == 3 && r.Height == 2);
}



static void BatchAppliesFiltersInOrder()
{
  
    var filters = new List<FilterRequest>
    {
        new(FilterNames.Grayscale),
        new(FilterNames.Brightness)
    };
    var result = ImageFilters.ApplyBatch(Sample(), filters);
    Assert(result.Image.Width == 3 && result.Image.Height == 2);
    Assert(result.Timings.Count == 2);

    for (var i = 0; i < result.Image.Pixels.Length; i += 3)
        Assert(result.Image.Pixels[i] == result.Image.Pixels[i + 1] &&
               result.Image.Pixels[i] == result.Image.Pixels[i + 2]);
}



static void MsiRoundtripNone()
{
    var src     = Sample();
    var decoded = MsiCodec.Decode(MsiCodec.Encode(src, compressed: false, compression: MsiCompression.None));
    Assert(decoded.Width == src.Width && decoded.Height == src.Height);
    Assert(decoded.Pixels.SequenceEqual(src.Pixels));
}

static void MsiRoundtripShannonFano()
{
    var src     = Sample();
    var decoded = MsiCodec.Decode(MsiCodec.Encode(src, compression: MsiCompression.ShannonFano));
    Assert(decoded.Width == src.Width && decoded.Height == src.Height);
    Assert(decoded.Pixels.SequenceEqual(src.Pixels));
}

static void MsiRoundtripHuffman()
{
    var src     = Sample();
    var bytes   = MsiCodec.Encode(src, compression: MsiCompression.Huffman);
    Assert(bytes[18] == (byte)MsiCompression.Huffman);
    var decoded = MsiCodec.Decode(bytes);
    Assert(decoded.Width == src.Width && decoded.Height == src.Height);
    Assert(decoded.Pixels.SequenceEqual(src.Pixels));
}

static void MsiCrcRejectsCorruption()
{
    var bytes = MsiCodec.Encode(Sample());
    bytes[30] ^= 0xff;
    try   { MsiCodec.Decode(bytes); throw new InvalidOperationException("Corrupt file was accepted."); }
    catch (InvalidDataException) { }
}

static void MsiGrayscaleChannelDecodesToRgbGrayscale()
{
    var bytes = MsiCodec.Encode(Sample(), compressed: false, colorSpace: MsiColorSpace.Linear);
    Assert(bytes[16] == 1);
    Assert(bytes[17] == (byte)MsiColorSpace.Linear);
    var decoded = MsiCodec.Decode(bytes);
    for (var i = 0; i < decoded.Pixels.Length; i += 3)
        Assert(decoded.Pixels[i] == decoded.Pixels[i + 1] && decoded.Pixels[i] == decoded.Pixels[i + 2]);
}

static void MsiYCbCrRoundtripIsClose()
{
    var src   = Sample();
    var bytes = MsiCodec.Encode(src, compressed: false, colorSpace: MsiColorSpace.YCbCr);
    Assert(bytes[16] == 3 && bytes[17] == (byte)MsiColorSpace.YCbCr);
    var decoded = MsiCodec.Decode(bytes);
    Assert(decoded.Width == src.Width && decoded.Height == src.Height);
    for (var i = 0; i < decoded.Pixels.Length; i++)
        Assert(Math.Abs(decoded.Pixels[i] - src.Pixels[i]) <= 1);
}

static void MsiHsvRoundtripIsClose()
{
    var src   = Sample();
    var bytes = MsiCodec.Encode(src, compressed: false, colorSpace: MsiColorSpace.Hsv);
    Assert(bytes[16] == 3 && bytes[17] == (byte)MsiColorSpace.Hsv);
    var decoded = MsiCodec.Decode(bytes);
    Assert(decoded.Width == src.Width && decoded.Height == src.Height);

    for (var i = 0; i < decoded.Pixels.Length; i++)
        Assert(Math.Abs(decoded.Pixels[i] - src.Pixels[i]) <= 3,
            $"Pixel[{i}]: expected ~{src.Pixels[i]} got {decoded.Pixels[i]}");
}

static void MsiMpeg1DownsamplingDecodesDimensions()
{
    var src   = Sample();
    var bytes = MsiCodec.Encode(src, compression: MsiCompression.Downsampling420Mpeg1);
    Assert(bytes[17] == (byte)MsiColorSpace.YCbCr);
    Assert(bytes[18] == (byte)MsiCompression.Downsampling420Mpeg1);
    var decoded = MsiCodec.Decode(bytes);
    Assert(decoded.Width == src.Width && decoded.Height == src.Height);
    Assert(decoded.Pixels.Length == src.Pixels.Length);
}

static void MsiMpeg2DownsamplingDecodesDimensions()
{
    var src   = Sample();
    var bytes = MsiCodec.Encode(src, compression: MsiCompression.Downsampling420Mpeg2);
    Assert(bytes[17] == (byte)MsiColorSpace.YCbCr);
    Assert(bytes[18] == (byte)MsiCompression.Downsampling420Mpeg2);
    var decoded = MsiCodec.Decode(bytes);
    Assert(decoded.Width == src.Width && decoded.Height == src.Height);
    Assert(decoded.Pixels.Length == src.Pixels.Length);
}

static void MsiFuzzDoesNotThrowUnhandled()
{
    var rng   = new Random(42);
    var bytes = MsiCodec.Encode(Sample());
    for (var attempt = 0; attempt < 50; attempt++)
    {
        var fuzzed = (byte[])bytes.Clone();
        
        fuzzed[rng.Next(fuzzed.Length)] ^= (byte)(1 << rng.Next(8));
        try   { MsiCodec.Decode(fuzzed); }
        catch (InvalidDataException)  { } 
        catch (OverflowException)     { } 
        catch (OutOfMemoryException)  { } 
    }
}



static void UiLoadsAllFilterChoices() => RunOnSta(() =>
{
    using var form  = new Form1();
    var combo = Control<ComboBox>(form, "filterCombo");
    Assert(combo.Items.Count == FilterNames.All.Length);
});

static void UiSelectsGrayscaleByDefault() => RunOnSta(() =>
{
    using var form  = new Form1();
    var combo = Control<ComboBox>(form, "filterCombo");
    Assert((string)combo.SelectedItem! == FilterNames.Grayscale);
});

static void UiDisablesImageActionsBeforeLoad() => RunOnSta(() =>
{
    using var form = new Form1();
    Assert(!Control<Button>(form, "applyButton").Enabled);
    Assert(!Control<Button>(form, "exportButton").Enabled);
    Assert(!Control<Button>(form, "addFilterButton").Enabled);
});

static void UiEnablesParameterInputForBrightness() => RunOnSta(() =>
{
    using var form  = new Form1();
    var combo = Control<ComboBox>(form, "filterCombo");
    combo.SelectedItem = FilterNames.Brightness;
    var input = Control<NumericUpDown>(form, "parameterInput");
    Assert(input.Enabled);
    Assert(input.Value == 25);
});

static void UiExposesExpectedZoomRange() => RunOnSta(() =>
{
    using var form = new Form1();
    var zoom = Control<TrackBar>(form, "zoomInput");
    Assert(zoom.Minimum == 25);
    Assert(zoom.Maximum == 300);
    Assert(zoom.Value   == 100);
});



static T Control<T>(Form1 form, string name) where T : class
{
    var field = typeof(Form1).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
    return field?.GetValue(form) as T ?? throw new InvalidOperationException($"Nema '{name}' kontrole.");
}

static void RunOnSta(Action action)
{
    Exception? exception = null;
    var thread = new Thread(() => { try { action(); } catch (Exception ex) { exception = ex; } });
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join();
    if (exception is not null) throw exception;
}

static void Assert(bool condition, string? message = null)
{
    if (!condition) throw new InvalidOperationException(message ?? "Assertion failed.");
}

namespace MmsImage.Core;

public sealed record FilterRequest(string Name, Dictionary<string, double>? Parameters = null)
{
    public double Get(string key, double fallback) =>
        Parameters is not null && Parameters.TryGetValue(key, out var value) ? value : fallback;
}

public sealed record FilterResult(ImageBuffer Image, IReadOnlyList<FilterTiming> Timings);

public sealed record FilterTiming(string Filter, long ElapsedMilliseconds);

public static class FilterNames
{
    public const string Grayscale = "grayscale";
    public const string Brightness = "brightness";
    public const string Smooth = "smooth";
    public const string EdgeHorizontal = "edge-horizontal";
    public const string EdgeVertical = "edge-vertical";
    public const string FlipHorizontal = "flip-horizontal";
    public const string FlipVertical = "flip-vertical";
    public const string Water = "water";
    public const string Stucki = "stucki";
    public const string HistogramEqualizing = "histogram-equalizing";

    public static readonly string[] All =
    [
        Grayscale,
        Brightness,
        Smooth,
        EdgeHorizontal,
        EdgeVertical,
        FlipHorizontal,
        FlipVertical,
        Water,
        Stucki,
        HistogramEqualizing
    ];
}

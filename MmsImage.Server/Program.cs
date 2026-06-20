using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json;
using MmsImage.Core;
using MmsImage.Server;

var builder = WebApplication.CreateBuilder(args);

// ── File logger (zahtev: logovanje na server strani u fajl) ──────────────────
var logPath = builder.Configuration["ServerLog"] ?? "server.log";
builder.Logging.AddProvider(new FileLoggerProvider(logPath));

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
});
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 20 * 1024 * 1024);

var app = builder.Build();
var sessions = new ConcurrentDictionary<string, ImageBuffer>();
var allowedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".msi"
};
var allowedMimeTypes = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
{
    [".png"] = ["image/png"],
    [".jpg"] = ["image/jpeg"],
    [".jpeg"] = ["image/jpeg"],
    [".bmp"] = ["image/bmp", "image/x-ms-bmp"],
    [".gif"] = ["image/gif"],
    [".msi"] = ["application/octet-stream", "application/x-msi", "image/x-msi"]
};

app.MapGet("/", () => Results.Ok(new
{
    service = "MMS Image Server",
    filters = FilterNames.All,
    endpoints = new[] { "POST /api/upload", "POST /api/process", "GET /api/sessions/{id}/export/{format}" }
}));

app.MapPost("/api/upload", async (HttpRequest request, ILoggerFactory loggerFactory) =>
{
    var logger = loggerFactory.CreateLogger("Upload");
    if (!request.HasFormContentType)
    {
        return Results.BadRequest(new { error = "Expected multipart/form-data." });
    }

    var form = await request.ReadFormAsync();
    var file = form.Files.GetFile("image");
    var user = form["user"].FirstOrDefault() ?? Environment.UserName;
    var loaded = await TryLoadImage(file, allowedExtensions, allowedMimeTypes);
    if (!loaded.Success)
    {
        logger.LogError("Upload failed for user {User}: {Error}", user, loaded.Error);
        return Results.BadRequest(new { error = loaded.Error });
    }

    var id = Guid.NewGuid().ToString("N");
    sessions[id] = loaded.Image!;
    logger.LogInformation("Uploaded image {SessionId} by {User}: {Width}x{Height}, {Bytes} bytes",
        id, user, loaded.Image!.Width, loaded.Image.Height, file!.Length);

    return Results.Ok(new { id, loaded.Image.Width, loaded.Image.Height });
});

app.MapPost("/api/process", async (HttpRequest request, ILoggerFactory loggerFactory) =>
{
    var logger = loggerFactory.CreateLogger("Process");
    if (!request.HasFormContentType)
    {
        return Results.BadRequest(new { error = "Expected multipart/form-data." });
    }

    var form = await request.ReadFormAsync();
    var user = form["user"].FirstOrDefault() ?? Environment.UserName;
    var output = form["output"].FirstOrDefault() ?? "png";
    var filtersJson = form["filters"].FirstOrDefault() ?? "[]";
    var sessionId = form["sessionId"].FirstOrDefault();
    var filters = JsonSerializer.Deserialize<List<FilterRequest>>(filtersJson, new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true
    }) ?? [];

    if (filters.Count == 0)
    {
        return Results.BadRequest(new { error = "At least one filter is required." });
    }

    ImageBuffer? image = null;
    IFormFile? upload = null;
    if (!string.IsNullOrWhiteSpace(sessionId) && sessions.TryGetValue(sessionId, out var fromSession))
    {
        image = fromSession;
    }
    else
    {
        upload = form.Files.GetFile("image");
        var loaded = await TryLoadImage(upload, allowedExtensions, allowedMimeTypes);
        if (!loaded.Success)
        {
            logger.LogError("Process upload failed for user {User}: {Error}", user, loaded.Error);
            return Results.BadRequest(new { error = loaded.Error });
        }

        image = loaded.Image;
    }

    if (image is null)
    {
        return Results.BadRequest(new { error = "Provide sessionId or image file." });
    }

    try
    {
        // Veličina ulaza: upload fajl ili procena iz ImageBuffer (width*height*3 bajta za RGB)
        var inputBytes = upload?.Length ?? (long)(image.Width * image.Height * 3);

        var sw = Stopwatch.StartNew();
        var result = ImageFilters.ApplyBatch(image, filters);
        sw.Stop();

        var bytes = EncodeOutput(result.Image, output);

        logger.LogInformation(
            "Processed request by {User}: filters={Filters}, elapsed={Elapsed}ms, inputBytes={InputBytes}, outputBytes={OutputBytes}",
            user, string.Join(",", filters.Select(f => f.Name)), sw.ElapsedMilliseconds, inputBytes, bytes.Length);
        foreach (var timing in result.Timings)
        {
            logger.LogInformation("Filter timing for {User}: filter={Filter}, elapsed={Elapsed}ms",
                user, timing.Filter, timing.ElapsedMilliseconds);
        }

        // Sačuvaj rezultat u sesiju — klijent može koristiti ovaj ID za dalji rad
        var newSessionId = Guid.NewGuid().ToString("N");
        sessions[newSessionId] = result.Image;
        logger.LogInformation("Saved processed image to session {NewSessionId} for user {User}", newSessionId, user);

        var contentType = ContentType(output);
        var fileName = $"processed.{NormalizeFormat(output)}";

        // Vraćamo novi sessionId i timings u response headerima
        var fileResult = Results.File(bytes, contentType, fileName, enableRangeProcessing: false);
        return new SessionFileResult(fileResult, newSessionId, result.Timings);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Processing failed for user {User}", user);
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapGet("/api/sessions/{id}/export/{format}", (string id, string format, ILoggerFactory loggerFactory) =>
{
    var logger = loggerFactory.CreateLogger("Export");
    if (!sessions.TryGetValue(id, out var image))
    {
        return Results.NotFound(new { error = "Session image was not found." });
    }

    try
    {
        var bytes = EncodeOutput(image, format);
        logger.LogInformation("Exported session {SessionId} as {Format}, bytes={Bytes}", id, format, bytes.Length);
        return Results.File(bytes, ContentType(format), $"image.{NormalizeFormat(format)}");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Export failed for session {SessionId}", id);
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.Run();

static async Task<(bool Success, ImageBuffer? Image, string? Error)> TryLoadImage(
    IFormFile? file,
    HashSet<string> allowedExtensions,
    Dictionary<string, string[]> allowedMimeTypes)
{
    if (file is null || file.Length == 0)
    {
        return (false, null, "Image file is missing.");
    }

    if (file.Length > 20 * 1024 * 1024)
    {
        return (false, null, "Upload limit is 20 MB.");
    }

    var safeFileName = Path.GetFileName(file.FileName);
    if (string.IsNullOrWhiteSpace(safeFileName) || safeFileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
    {
        return (false, null, "Invalid image file name.");
    }

    var extension = Path.GetExtension(safeFileName);
    if (!allowedExtensions.Contains(extension))
    {
        return (false, null, "Unsupported image extension.");
    }

    if (!allowedMimeTypes.TryGetValue(extension, out var validMimeTypes) ||
        !validMimeTypes.Contains(file.ContentType, StringComparer.OrdinalIgnoreCase))
    {
        return (false, null, "Unsupported image MIME type.");
    }

    await using var stream = file.OpenReadStream();
    try
    {
        if (extension.Equals(".msi", StringComparison.OrdinalIgnoreCase))
        {
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            return (true, MsiCodec.Decode(memory.ToArray()), null);
        }

        using var bitmap = new Bitmap(stream);
        return (true, ImageBuffer.FromBitmap(bitmap), null);
    }
    catch (Exception ex)
    {
        return (false, null, $"Invalid image data: {ex.Message}");
    }
}

static byte[] EncodeOutput(ImageBuffer image, string format)
{
    if (format.Equals("msi", StringComparison.OrdinalIgnoreCase))
    {
        return MsiCodec.Encode(image);
    }

    using var bitmap = image.ToBitmap();
    using var memory = new MemoryStream();
    bitmap.Save(memory, ImageFormatFor(format));
    return memory.ToArray();
}

static ImageFormat ImageFormatFor(string format) =>
    NormalizeFormat(format) switch
    {
        "jpg" => ImageFormat.Jpeg,
        "jpeg" => ImageFormat.Jpeg,
        "bmp" => ImageFormat.Bmp,
        "gif" => ImageFormat.Gif,
        "png" => ImageFormat.Png,
        _ => throw new InvalidOperationException("Unsupported output format.")
    };

static string ContentType(string format) =>
    NormalizeFormat(format) switch
    {
        "jpg" or "jpeg" => "image/jpeg",
        "bmp" => "image/bmp",
        "gif" => "image/gif",
        "msi" => "application/octet-stream",
        _ => "image/png"
    };

static string NormalizeFormat(string format) => format.Trim().TrimStart('.').ToLowerInvariant();

/// <summary>
/// Wrapper koji delegira pisanje IResult-u, ali pre toga dodaje
/// X-Session-Id i X-Filter-Timings headere kako bi klijent mogao da
/// prati sesiju i loguje vreme izvršenja po filteru.
/// </summary>
sealed class SessionFileResult(IResult inner, string sessionId, IReadOnlyList<FilterTiming> timings) : IResult
{
    public async Task ExecuteAsync(HttpContext context)
    {
        context.Response.Headers["X-Session-Id"] = sessionId;
        // Format: "grayscale=5,brightness=12" — klijent parsira i loguje
        var timingHeader = string.Join(",", timings.Select(t => $"{t.Filter}={t.ElapsedMilliseconds}"));
        if (!string.IsNullOrEmpty(timingHeader))
            context.Response.Headers["X-Filter-Timings"] = timingHeader;
        await inner.ExecuteAsync(context);
    }
}
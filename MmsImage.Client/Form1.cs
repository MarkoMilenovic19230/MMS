using System.Diagnostics;
using System.Drawing.Imaging;
using System.Net.Http.Headers;
using System.Text.Json;
using MmsImage.Core;

namespace MmsImage.Client;

public partial class Form1 : Form
{
    private readonly HttpClient httpClient = new() { BaseAddress = new Uri("http://localhost:5280") };


    private readonly LinkedList<ImageBuffer> undoHistory = new();
    private readonly LinkedList<ImageBuffer> redoHistory = new();
    private const int MaxUndoDepth = 3;


    private readonly List<FilterRequest> filterQueue = new();

    private ImageBuffer? originalImage;
    private ImageBuffer? currentImage;

    // Session ID koji server dodeljuje — koristimo za dalju obradu bez ponovnog upload-a
    private string? _sessionId;

    // Pan state
    private bool _isPanning;
    private Point _panStart;
    private Point _panOrigin;

    public Form1()
    {
        InitializeComponent();
        filterCombo.Items.AddRange(FilterNames.All.Cast<object>().ToArray());
        filterCombo.SelectedIndex = 0;
        UpdateButtons();
        Log("Client started.");
    }



    private async void loadButton_Click(object? sender, EventArgs e)
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.msi|All files|*.*"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            currentImage = await LoadImageAsync(dialog.FileName);
            originalImage = currentImage.Clone();
            _sessionId = await UploadImageToServerAsync(dialog.FileName);   // Dobij session ID od servera
            undoHistory.Clear();
            redoHistory.Clear();
            originalPictureBox.Location = new Point(0, 0);
            resultPictureBox.Location = new Point(0, 0);
            RefreshImages();
            statusLabel.Text = $"Loaded {Path.GetFileName(dialog.FileName)} ({currentImage.Width}x{currentImage.Height})";
            Log($"Loaded {dialog.FileName}");
        }
        catch (Exception ex)
        {
            Log($"ERROR load: {ex.Message}");
            MessageBox.Show(this, ex.Message, "Load failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { UpdateButtons(); }
    }



    private void addFilterButton_Click(object? sender, EventArgs e)
    {
        if (filterCombo.SelectedItem is not string filter) return;
        var request = BuildFilter(filter);
        filterQueue.Add(request);
        var label = request.Parameters is { Count: > 0 }
            ? $"{filter} ({string.Join(", ", request.Parameters.Select(kv => $"{kv.Key}={kv.Value}"))})"
            : filter;
        batchList.Items.Add(label);
        UpdateButtons();
        Log($"Queued filter: {filter}");
    }

    private void removeFilterButton_Click(object? sender, EventArgs e)
    {
        var idx = batchList.SelectedIndex;
        if (idx < 0) return;
        filterQueue.RemoveAt(idx);
        batchList.Items.RemoveAt(idx);
        UpdateButtons();
    }

    private void clearBatchButton_Click(object? sender, EventArgs e)
    {
        filterQueue.Clear();
        batchList.Items.Clear();
        UpdateButtons();
    }



    private async void applyButton_Click(object? sender, EventArgs e)
    {
        if (currentImage is null) return;
        if (filterQueue.Count == 0)
        {
            MessageBox.Show(this, "Add at least one filter to the queue first.", "No filters", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            SetBusy(true);
            var sw = Stopwatch.StartNew();
            var processed = await ProcessBatchOnServerAsync(currentImage, filterQueue);
            sw.Stop();

            PushUndo(currentImage);
            currentImage = processed;
            redoHistory.Clear();
            RefreshImages();

            var names = string.Join(" → ", filterQueue.Select(f => f.Name));
            statusLabel.Text = $"Applied [{names}] in {sw.ElapsedMilliseconds} ms";
            Log($"Batch filters=[{names}], elapsed={sw.ElapsedMilliseconds}ms");


            filterQueue.Clear();
            batchList.Items.Clear();
        }
        catch (Exception ex)
        {
            Log($"ERROR apply: {ex.Message}");
            MessageBox.Show(this, ex.Message, "Processing failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { SetBusy(false); UpdateButtons(); }
    }



    private void undoButton_Click(object? sender, EventArgs e)
    {
        if (currentImage is null || undoHistory.Count == 0) return;
        redoHistory.AddFirst(currentImage.Clone());
        currentImage = undoHistory.Last!.Value;
        undoHistory.RemoveLast();
        _sessionId = null;   // Lokalni state — sesija na serveru više nije u sync
        RefreshImages();
        UpdateButtons();
        Log("Undo");
    }

    private void redoButton_Click(object? sender, EventArgs e)
    {
        if (currentImage is null || redoHistory.Count == 0) return;
        undoHistory.AddLast(currentImage.Clone());
        TrimUndo();
        currentImage = redoHistory.First!.Value;
        redoHistory.RemoveFirst();
        _sessionId = null;   // Lokalni state — sesija na serveru više nije u sync
        RefreshImages();
        UpdateButtons();
        Log("Redo");
    }



    private void exportButton_Click(object? sender, EventArgs e)
    {
        if (currentImage is null) return;
        using var dialog = new SaveFileDialog
        {
            Filter = "PNG|*.png|JPEG|*.jpg|BMP|*.bmp|GIF|*.gif|MSI|*.msi",
            FileName = "processed.png"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var extension = Path.GetExtension(dialog.FileName).ToLowerInvariant();
            if (extension == ".msi")
            {
                File.WriteAllBytes(dialog.FileName, MsiCodec.Encode(currentImage));
            }
            else
            {
                using var bitmap = currentImage.ToBitmap();
                bitmap.Save(dialog.FileName, ImageFormatFor(extension));
            }
            statusLabel.Text = $"Exported {Path.GetFileName(dialog.FileName)}";
            Log($"Exported {dialog.FileName}");
        }
        catch (Exception ex)
        {
            Log($"ERROR export: {ex.Message}");
            MessageBox.Show(this, ex.Message, "Export failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }



    private void zoomInput_ValueChanged(object? sender, EventArgs e) => RefreshImages();

    private void filterCombo_SelectedIndexChanged(object? sender, EventArgs e)
    {
        var filter = filterCombo.SelectedItem as string;
        parameterInput.Enabled = filter is FilterNames.Brightness or FilterNames.Smooth or FilterNames.Water;

        parameterInput.Value = filter switch
        {
            FilterNames.Brightness => 25,
            FilterNames.Smooth => 1,
            FilterNames.Water => 5,

            _ => 0
        };
    }



    private FilterRequest BuildFilter(string filter)
    {
        var raw = (double)parameterInput.Value;
        var parameters = filter switch
        {
            FilterNames.Brightness => new Dictionary<string, double> { ["amount"] = raw },
            FilterNames.Smooth => new Dictionary<string, double> { ["radius"] = Math.Max(1, raw) },
            FilterNames.Water => new Dictionary<string, double> { ["amplitude"] = raw, ["wavelength"] = 32 },
            _ => new Dictionary<string, double>()
        };
        return new FilterRequest(filter, parameters);
    }

    /// <summary>
    /// Šalje batch filtera serveru. Ako postoji aktivna sesija, koristi sessionId
    /// umesto ponovnog slanja cele slike. Ažurira _sessionId iz response headera.
    /// </summary>
    private async Task<ImageBuffer> ProcessBatchOnServerAsync(ImageBuffer image, IReadOnlyList<FilterRequest> filters)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(Environment.UserName), "user");
        form.Add(new StringContent("png"), "output");
        form.Add(new StringContent(JsonSerializer.Serialize(filters)), "filters");

        if (!string.IsNullOrEmpty(_sessionId))
        {
            // Koristi postojeću sesiju — bez upload-a slike
            form.Add(new StringContent(_sessionId), "sessionId");
        }
        else
        {
            // Nema sesije (npr. .msi učitan lokalno) — pošalji sliku
            using var bitmap = image.ToBitmap();
            await using var imageStream = new MemoryStream();
            bitmap.Save(imageStream, System.Drawing.Imaging.ImageFormat.Png);
            imageStream.Position = 0;
            using var imageContent = new StreamContent(imageStream);
            imageContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
            form.Add(imageContent, "image", "image.png");
        }

        using var response = await httpClient.PostAsync("/api/process", form);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(System.Text.Encoding.UTF8.GetString(bytes));

        // Ažuriraj sessionId iz response headera (server čuva rezultat u novoj sesiji)
        if (response.Headers.TryGetValues("X-Session-Id", out var values))
            _sessionId = values.FirstOrDefault();

        // Loguj vreme izvršenja po filteru (zahtev: klijent loguje filter + vreme izvršenja)
        if (response.Headers.TryGetValues("X-Filter-Timings", out var timingValues))
        {
            var timingStr = timingValues.FirstOrDefault() ?? string.Empty;
            foreach (var entry in timingStr.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = entry.Split('=');
                if (parts.Length == 2)
                    Log($"FilterTiming user={Environment.UserName} filter={parts[0]} elapsed={parts[1]}ms");
            }
        }

        await using var resultStream = new MemoryStream(bytes);
        using var resultBitmap = new System.Drawing.Bitmap(resultStream);
        return ImageBuffer.FromBitmap(resultBitmap);
    }

    /// <summary>
    /// Upload-uje sliku na server i vraća dodeljeni session ID.
    /// Za .msi fajlove — pošalji kao octet-stream.
    /// </summary>
    private async Task<string?> UploadImageToServerAsync(string filePath)
    {
        try
        {
            var ext = Path.GetExtension(filePath).ToLowerInvariant();
            var mime = ext switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".bmp" => "image/bmp",
                ".gif" => "image/gif",
                ".msi" => "application/octet-stream",
                _ => "image/png"
            };

            await using var fileStream = File.OpenRead(filePath);
            using var form = new MultipartFormDataContent();
            using var fileContent = new StreamContent(fileStream);
            fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(mime);
            form.Add(fileContent, "image", Path.GetFileName(filePath));
            form.Add(new StringContent(Environment.UserName), "user");

            using var response = await httpClient.PostAsync("/api/upload", form);
            if (!response.IsSuccessStatusCode)
            {
                Log($"WARN upload to server failed — will send image per request.");
                return null;
            }

            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.GetProperty("id").GetString();
        }
        catch (Exception ex)
        {
            Log($"WARN upload to server: {ex.Message}");
            return null;   // fallback: šaljemo sliku direktno pri process pozivu
        }
    }

    private static async Task<ImageBuffer> LoadImageAsync(string path)
    {
        if (Path.GetExtension(path).Equals(".msi", StringComparison.OrdinalIgnoreCase))
            return MsiCodec.Decode(await File.ReadAllBytesAsync(path));
        using var bitmap = new System.Drawing.Bitmap(path);
        return ImageBuffer.FromBitmap(bitmap);
    }

    private void PushUndo(ImageBuffer image)
    {
        undoHistory.AddLast(image.Clone());
        TrimUndo();
    }

    private void TrimUndo()
    {
        while (undoHistory.Count > MaxUndoDepth)
            undoHistory.RemoveFirst();
    }

    private void RefreshImages()
    {
        SetPicture(originalPictureBox, originalImage);
        SetPicture(resultPictureBox, currentImage);
    }

    private void SetPicture(PictureBox pictureBox, ImageBuffer? image)
    {
        pictureBox.Image?.Dispose();
        if (image is null) { pictureBox.Image = null; return; }

        var zoom = zoomInput.Value / 100.0;
        var w = (int)(image.Width * zoom);
        var h = (int)(image.Height * zoom);

        var bmp = image.ToBitmap();
        pictureBox.Image = bmp;
        pictureBox.Size = new System.Drawing.Size(w, h);

        // Reset pan to (0,0) only when image or zoom changes cause size to
        // fit entirely inside the panel — otherwise keep current scroll position.
        var panel = pictureBox.Parent as Panel;
        if (panel is not null)
        {
            if (w <= panel.ClientSize.Width && h <= panel.ClientSize.Height)
            {
                pictureBox.Location = new Point(0, 0);
            }
        }
    }

    // ── Pan handlers ────────────────────────────────────────────────────────
    private void pictureBox_MouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        _isPanning = true;
        _panStart = e.Location;
        var pb = (PictureBox)sender!;
        _panOrigin = pb.Location;
        pb.Cursor = Cursors.Hand;
    }

    private void pictureBox_MouseMove(object? sender, MouseEventArgs e)
    {
        if (!_isPanning) return;
        var pb = (PictureBox)sender!;
        var panel = pb.Parent as Panel;
        if (panel is null) return;

        var dx = e.X - _panStart.X;
        var dy = e.Y - _panStart.Y;
        var newX = _panOrigin.X + dx;
        var newY = _panOrigin.Y + dy;

        // Clamp so the image cannot be dragged completely out of view
        var maxX = panel.ClientSize.Width / 2;
        var maxY = panel.ClientSize.Height / 2;
        var minX = panel.ClientSize.Width - pb.Width - maxX;
        var minY = panel.ClientSize.Height - pb.Height - maxY;

        pb.Location = new Point(
            Math.Max(minX, Math.Min(maxX, newX)),
            Math.Max(minY, Math.Min(maxY, newY)));
    }

    private void pictureBox_MouseUp(object? sender, MouseEventArgs e)
    {
        _isPanning = false;
        if (sender is PictureBox pb) pb.Cursor = Cursors.Default;
    }

    private void UpdateButtons()
    {
        var hasImage = currentImage is not null;
        addFilterButton.Enabled = hasImage;
        applyButton.Enabled = hasImage && filterQueue.Count > 0;
        exportButton.Enabled = hasImage;
        undoButton.Enabled = undoHistory.Count > 0;
        redoButton.Enabled = redoHistory.Count > 0;
        removeFilterButton.Enabled = batchList.Items.Count > 0;
        clearBatchButton.Enabled = batchList.Items.Count > 0;
    }

    private void SetBusy(bool busy)
    {
        loadButton.Enabled = !busy;
        applyButton.Enabled = !busy && currentImage is not null && filterQueue.Count > 0;
        exportButton.Enabled = !busy && currentImage is not null;
        Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
    }

    private static ImageFormat ImageFormatFor(string extension) =>
        extension switch
        {
            ".jpg" or ".jpeg" => ImageFormat.Jpeg,
            ".bmp" => ImageFormat.Bmp,
            ".gif" => ImageFormat.Gif,
            _ => ImageFormat.Png
        };

    private static void Log(string message)
    {
        var line = $"{DateTimeOffset.Now:O} {Environment.UserName} {message}{Environment.NewLine}";
        try { File.AppendAllText("client.log", line); } catch { }
    }

    private void Form1_Load(object sender, EventArgs e) { }

    private void splitContainer_Panel2_Paint(object sender, PaintEventArgs e) { }
    private void splitContainer_Panel1_Paint(object sender, PaintEventArgs e) { }
    private void splitContainer_Panel1_Paint_1(object sender, PaintEventArgs e) { }
}
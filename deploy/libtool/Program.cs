using System.Drawing;
using System.Drawing.Imaging;
using LibraryEditor;

var command = args.Length > 0 ? args[0] : "info";
string Arg(string name, string fallback = null)
{
    var i = Array.IndexOf(args, "--" + name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
}
int[] ParseIndices(string spec)
{
    var result = new List<int>();
    foreach (var part in spec.Split(',', StringSplitOptions.RemoveEmptyEntries))
    {
        var range = part.Split('-');
        if (range.Length == 2 && int.TryParse(range[0], out var a) && int.TryParse(range[1], out var b))
            for (var i = a; i <= b; i++) result.Add(i);
        else if (int.TryParse(part, out var single)) result.Add(single);
    }
    return result.ToArray();
}

if (command == "info")
{
    var lib = new MLibraryV2(Arg("lib"));
    Console.WriteLine($"version=3 images={lib.Images.Count}");
    lib.Close();
    return 0;
}

if (command == "dump")
{
    var lib = new MLibraryV2(Arg("lib"));
    var indices = ParseIndices(Arg("indices", "0-20"));
    var scale = int.Parse(Arg("scale", "1"));
    var bitmaps = new List<(int index, Bitmap bmp)>();
    foreach (var index in indices)
    {
        if (index < 0 || index >= lib.Images.Count) continue;
        try
        {
            var mi = lib.GetMImage(index);
            var bmp = mi?.Image ?? lib.GetPreview(index);
            if (bmp == null || bmp.Width == 0 || bmp.Height == 0) continue;
            bitmaps.Add((index, bmp));
        }
        catch { }
    }
    lib.Close();
    if (bitmaps.Count == 0) { Console.WriteLine("nothing to dump"); return 1; }

    var cellW = bitmaps.Max(x => x.bmp.Width) + 20;
    var cellH = bitmaps.Max(x => x.bmp.Height) + 24;
    var cols = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(bitmaps.Count)));
    var rows = (int)Math.Ceiling(bitmaps.Count / (double)cols);
    var outBmp = new Bitmap(cellW * cols, cellH * rows);
    using (var g = Graphics.FromImage(outBmp))
    {
        g.Clear(Color.FromArgb(255, 40, 40, 40));
        using var font = new Font("Consolas", 10f);
        using var brush = new SolidBrush(Color.Yellow);
        for (var i = 0; i < bitmaps.Count; i++)
        {
            var cx = (i % cols) * cellW;
            var cy = (i / cols) * cellH;
            g.DrawString(bitmaps[i].index.ToString(), font, brush, cx + 2, cy + 2);
            g.DrawImage(bitmaps[i].bmp, cx + 10, cy + 18, bitmaps[i].bmp.Width, bitmaps[i].bmp.Height);
        }
    }
    var outPath = Arg("out", "dump.png");
    outBmp.Save(outPath, ImageFormat.Png);
    Console.WriteLine($"saved {outPath} {outBmp.Width}x{outBmp.Height} images={bitmaps.Count}");
    return 0;
}

if (command == "replace")
{
    var lib = new MLibraryV2(Arg("lib"));
    var index = int.Parse(Arg("index"));
    var imagePath = Arg("image");
    var old = lib.Images[index];
    using var bmp = new Bitmap(imagePath);
    lib.ReplaceImage(index, (Bitmap)bmp.Clone(), old.X, old.Y, Arg("removeBlack", "true") != "false");
    lib.Save();
    Console.WriteLine($"replaced {Path.GetFileName(Arg("lib"))}[{index}] with {Path.GetFileName(imagePath)} ({bmp.Width}x{bmp.Height})");
    return 0;
}

if (command == "export")
{
    var lib = new MLibraryV2(Arg("lib"));
    var dir = Arg("out");
    Directory.CreateDirectory(dir);
    foreach (var index in ParseIndices(Arg("indices", "0")))
    {
        if (index < 0 || index >= lib.Images.Count) continue;
        var mi = lib.GetMImage(index);
        var bmp = mi?.Image ?? lib.GetPreview(index);
        if (bmp == null) continue;
        bmp.Save(Path.Combine(dir, $"_{index}.png"), ImageFormat.Png);
    }
    lib.Close();
    Console.WriteLine("exported");
    return 0;
}

if (command == "cropsheet")
{
    var libPath = Arg("lib");
    var lib = new MLibraryV2(libPath);
    var listPath = Arg("list");
    var entries = System.Text.Json.JsonSerializer.Deserialize<List<CropEntry>>(File.ReadAllText(listPath));
    var cols = int.Parse(Arg("cols", "6"));
    var scale = int.Parse(Arg("scale", "3"));
    var pad = int.Parse(Arg("pad", "7"));
    var labelH = 13;
    var items = new List<(CropEntry e, Bitmap bmp)>();
    foreach (var e in entries)
    {
        if (e.index < 0 || e.index >= lib.Images.Count) continue;
        var mi = lib.GetMImage(e.index);
        var img = mi?.Image;
        if (img == null) continue;
        int x = e.x, y = e.y, w = e.w, h = e.h;
        if (w <= 0 || h <= 0) { x = 0; y = 0; w = img.Width; h = img.Height; }
        x = Math.Max(0, Math.Min(img.Width - 1, x));
        y = Math.Max(0, Math.Min(img.Height - 1, y));
        w = Math.Min(w, img.Width - x);
        h = Math.Min(h, img.Height - y);
        if (w <= 0 || h <= 0) continue;
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
            g.DrawImage(img, new Rectangle(0, 0, w, h), new Rectangle(x, y, w, h), GraphicsUnit.Pixel);
        items.Add((e, bmp));
    }
    lib.Close();
    if (items.Count == 0) { Console.WriteLine("nothing"); return 1; }
    var cells = new List<(int col, int row)>();
    var colW = new int[cols];
    var rowH = new List<int>();
    for (var i = 0; i < items.Count; i++)
    {
        var c = i % cols; var r = i / cols;
        if (r >= rowH.Count) rowH.Add(0);
        rowH[r] = Math.Max(rowH[r], items[i].bmp.Height * scale + labelH + pad * 2);
        colW[c] = Math.Max(colW[c], items[i].bmp.Width * scale + pad * 2);
        cells.Add((c, r));
    }
    int totalW = colW.Sum(), totalH = rowH.Sum();
    using var sheet = new Bitmap(totalW, totalH);
    using (var g = Graphics.FromImage(sheet))
    {
        g.Clear(Color.FromArgb(255, 24, 24, 28));
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        using var font = new Font("Consolas", 9f);
        using var brush = new SolidBrush(Color.Yellow);
        int ox = 0;
        var colX = new int[cols];
        for (var c = 0; c < cols; c++) { colX[c] = ox; ox += colW[c]; }
        int oy = 0;
        var rowY = new int[rowH.Count];
        for (var r = 0; r < rowH.Count; r++) { rowY[r] = oy; oy += rowH[r]; }
        for (var i = 0; i < items.Count; i++)
        {
            var (c, r) = cells[i];
            var ix = colX[c] + pad; var iy = rowY[r] + pad + labelH;
            g.DrawString(items[i].e.label ?? items[i].e.index.ToString(), font, brush, ix, rowY[r] + pad - 2);
            g.DrawImage(items[i].bmp, ix, iy, items[i].bmp.Width * scale, items[i].bmp.Height * scale);
        }
    }
    var outPath = Arg("out", "cropsheet.png");
    sheet.Save(outPath, ImageFormat.Png);
    Console.WriteLine($"saved {outPath} {sheet.Width}x{sheet.Height} items={items.Count} rows={rowH.Count}");
    foreach (var it in items) it.bmp.Dispose();
    return 0;
}


if (command == "localize")
{
    var libPath = Arg("lib");
    var configPath = Arg("config");
    var lib = new MLibraryV2(libPath);
    var entries = System.Text.Json.JsonSerializer.Deserialize<List<LocalizeEntry>>(File.ReadAllText(configPath));
    var replaced = 0;
    foreach (var entry in entries)
    {
        if (entry.index < 0 || entry.index >= lib.Images.Count) continue;
        var mi = lib.GetMImage(entry.index);
        if (mi == null) continue;
        var replacement = entry.w > 0 && entry.h > 0 ? RenderRectEntry(mi, entry) : RenderEntry(mi, entry);
        if (replacement == null) continue;
        lib.ReplaceImage(entry.index, replacement, mi.X, mi.Y, false);
        replaced++;
        Console.WriteLine($"index {entry.index}: {entry.text} ({replacement.Width}x{replacement.Height}, {entry.style})");
    }
    lib.Save();
    Console.WriteLine($"saved {Path.GetFileName(libPath)} replaced={replaced}");
    return 0;
}



if (command == "grid")
{
    var libPath = Arg("lib");
    var lib = new MLibraryV2(libPath);
    var index = int.Parse(Arg("index"));
    var scale = int.Parse(Arg("scale", "2"));
    var step = int.Parse(Arg("step", "20"));
    var mi = lib.GetMImage(index);
    var img = mi?.Image;
    if (img == null) { Console.WriteLine("no image"); return 1; }
    var cropX = int.Parse(Arg("cx", "0"));
    var cropY = int.Parse(Arg("cy", "0"));
    var cropW = int.Parse(Arg("cw", img.Width.ToString()));
    var cropH = int.Parse(Arg("ch", img.Height.ToString()));
    cropW = Math.Min(cropW, img.Width - cropX);
    cropH = Math.Min(cropH, img.Height - cropY);
    using var bmp = new Bitmap(cropW * scale, cropH * scale);
    using (var g = Graphics.FromImage(bmp))
    {
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        g.DrawImage(img, new Rectangle(0, 0, cropW * scale, cropH * scale), new Rectangle(cropX, cropY, cropW, cropH), GraphicsUnit.Pixel);
        using var pen = new Pen(Color.FromArgb(120, 0, 255, 0), 1);
        using var font = new Font("Consolas", 8f);
        using var brush = new SolidBrush(Color.Lime);
        for (var x = cropX; x <= cropX + cropW; x += step)
        {
            var sx = (x - cropX) * scale;
            g.DrawLine(pen, sx, 0, sx, bmp.Height);
            g.DrawString(x.ToString(), font, brush, sx + 1, 1);
        }
        for (var y = cropY; y <= cropY + cropH; y += step)
        {
            var sy = (y - cropY) * scale;
            g.DrawLine(pen, 0, sy, bmp.Width, sy);
            g.DrawString(y.ToString(), font, brush, 1, sy + 1);
        }
    }
    var outPath = Arg("out", "grid.png");
    bmp.Save(outPath, ImageFormat.Png);
    Console.WriteLine($"saved {outPath} {img.Width}x{img.Height} (scale {scale}, step {step})");
    return 0;
}

if (command == "sheets")
{
    var libPath = Arg("lib");
    var lib = new MLibraryV2(libPath);
    var outDir = Arg("out", "sheets");
    Directory.CreateDirectory(outDir);
    var minH = int.Parse(Arg("minh", "8"));
    var maxH = int.Parse(Arg("maxh", "40"));
    var minW = int.Parse(Arg("minw", "16"));
    var maxW = int.Parse(Arg("maxw", "400"));
    var perSheet = int.Parse(Arg("per", "60"));
    var scale = int.Parse(Arg("scale", "2"));
    var candidates = new List<(int index, Bitmap bmp)>();
    for (var i = 0; i < lib.Images.Count; i++)
    {
        var mi = lib.GetMImage(i);
        var img = mi?.Image;
        if (img == null || img.Width < minW || img.Width > maxW || img.Height < minH || img.Height > maxH) continue;
        var hasPixel = false;
        for (var y = 0; y < img.Height && !hasPixel; y++)
            for (var x = 0; x < img.Width; x++)
                if (img.GetPixel(x, y).A > 8) { hasPixel = true; break; }
        if (hasPixel) candidates.Add((i, img));
    }
    Console.WriteLine($"candidates={candidates.Count}");
    var page = 0;
    for (var start = 0; start < candidates.Count; start += perSheet)
    {
        var slice = candidates.Skip(start).Take(perSheet).ToList();
        var cellW = Math.Max(120, slice.Max(x => x.bmp.Width) * scale + 12);
        var cellH = Math.Max(40, slice.Max(x => x.bmp.Height) * scale + 22);
        var cols = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(slice.Count)));
        var rows = (int)Math.Ceiling(slice.Count / (double)cols);
        using var bmp = new Bitmap(cellW * cols, cellH * rows);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(255, 35, 35, 35));
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            using var font = new Font("Consolas", 9f);
            using var brush = new SolidBrush(Color.Yellow);
            for (var k = 0; k < slice.Count; k++)
            {
                var x = (k % cols) * cellW;
                var y = (k / cols) * cellH;
                g.DrawString(slice[k].index.ToString(), font, brush, x + 2, y + 2);
                g.DrawImage(slice[k].bmp, x + 6, y + 16, slice[k].bmp.Width * scale, slice[k].bmp.Height * scale);
            }
        }
        var pagePath = Path.Combine(outDir, $"page{page:00}.png");
        bmp.Save(pagePath, ImageFormat.Png);
        Console.WriteLine($"saved {pagePath} images={slice.Count} indices {slice[0].index}..{slice[^1].index}");
        page++;
    }
    lib.Close();
    return 0;
}

if (command == "lines")
{
    var lib = new MLibraryV2(Arg("lib"));
    var indices = ParseIndices(Arg("indices"));
    var lum = double.Parse(Arg("lum", "140"));
    var results = new List<CropEntry>();
    foreach (var index in indices)
    {
        if (index < 0 || index >= lib.Images.Count) continue;
        var mi = lib.GetMImage(index);
        var img = mi?.Image;
        if (img == null) continue;
        int w = img.Width, h = img.Height;
        int x0 = Math.Max(0, int.Parse(Arg("x0", "0")));
        int x1 = Math.Min(w, int.Parse(Arg("x1", w.ToString())));
        int y0 = Math.Max(0, int.Parse(Arg("y0", "0")));
        int y1 = Math.Min(h, int.Parse(Arg("y1", h.ToString())));
        var rows = new bool[h];
        for (var y = y0; y < y1; y++)
            for (var x = x0; x < x1; x++)
            {
                var c = img.GetPixel(x, y);
                if (c.A < 40) continue;
                if (0.299 * c.R + 0.587 * c.G + 0.114 * c.B >= lum) { rows[y] = true; break; }
            }
        int bandStart = -1;
        var bands = new List<(int a, int b)>();
        for (var y = 0; y <= h; y++)
        {
            bool on = y < h && rows[y];
            if (on && bandStart < 0) bandStart = y;
            if (!on && bandStart >= 0) { bands.Add((bandStart, y - 1)); bandStart = -1; }
        }
        foreach (var (a, b) in bands)
        {
            if (b - a < 2) continue;
            int minX = w, maxX = -1;
            for (var y = a; y <= b; y++)
                for (var x = x0; x < x1; x++)
                {
                    var c = img.GetPixel(x, y);
                    if (c.A < 40) continue;
                    if (0.299 * c.R + 0.587 * c.G + 0.114 * c.B >= lum) { if (x < minX) minX = x; if (x > maxX) maxX = x; }
                }
            if (maxX < 0) continue;
            int pad = 2;
            int bx = Math.Max(0, minX - pad), by = Math.Max(0, a - pad);
            results.Add(new CropEntry { index = index, x = bx, y = by, w = Math.Min(w - bx, maxX - minX + 1 + pad * 2), h = Math.Min(h - by, b - a + 1 + pad * 2), label = index + ":y" + a });
        }
    }
    lib.Close();
    var outPath = Arg("out", "lines.json");
    File.WriteAllText(outPath, System.Text.Json.JsonSerializer.Serialize(results, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    Console.WriteLine($"saved {outPath} boxes={results.Count}");
    return 0;
}

if (command == "textbox")
{
    var lib = new MLibraryV2(Arg("lib"));
    var indices = ParseIndices(Arg("indices", "0-10"));
    var minLum = double.Parse(Arg("lum", "168"));
    var results = new List<CropEntry>();
    foreach (var index in indices)
    {
        if (index < 0 || index >= lib.Images.Count) continue;
        var mi = lib.GetMImage(index);
        var img = mi?.Image;
        if (img == null || img.Width < 12 || img.Height < 8) continue;
        int w = img.Width, h = img.Height;
        int mx = w >= 90 ? (int)(w * 0.08) : Math.Max(2, w / 14);
        int my = h >= 30 ? (int)(h * 0.12) : Math.Max(1, h / 10);
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (var y = my; y < h - my; y++)
            for (var x = mx; x < w - mx; x++)
            {
                var c = img.GetPixel(x, y);
                if (c.A < 40) continue;
                double lum = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                if (lum >= minLum) { if (x < minX) minX = x; if (y < minY) minY = y; if (x > maxX) maxX = x; if (y > maxY) maxY = y; }
            }
        if (maxX < 0) continue;
        int pad = 3;
        int bx = Math.Max(0, minX - pad), by = Math.Max(0, minY - pad);
        int bw = Math.Min(w - bx, maxX - minX + 1 + pad * 2), bh = Math.Min(h - by, maxY - minY + 1 + pad * 2);
        results.Add(new CropEntry { index = index, x = bx, y = by, w = bw, h = bh, label = index.ToString() });
    }
    lib.Close();
    var outPath = Arg("out", "boxes.json");
    File.WriteAllText(outPath, System.Text.Json.JsonSerializer.Serialize(results, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    Console.WriteLine($"saved {outPath} boxes={results.Count}");
    return 0;
}

if (command == "boxes")
{
    // draw red rects on full-image crops for verification
    var lib = new MLibraryV2(Arg("lib"));
    var boxes = System.Text.Json.JsonSerializer.Deserialize<List<CropEntry>>(File.ReadAllText(Arg("boxes")));
    var indices = ParseIndices(Arg("indices", string.Join(",", boxes.Select(b => b.index).Distinct())));
    var scale = int.Parse(Arg("scale", "3"));
    var cols = int.Parse(Arg("cols", "4"));
    var pad = int.Parse(Arg("pad", "8"));
    var byIndex = new Dictionary<int, List<CropEntry>>();
    foreach (var b in boxes) { if (!byIndex.ContainsKey(b.index)) byIndex[b.index] = new List<CropEntry>(); byIndex[b.index].Add(b); }
    var items = new List<(int index, Bitmap bmp, CropEntry box)>();
    foreach (var index in indices)
    {
        if (index < 0 || index >= lib.Images.Count) continue;
        var mi = lib.GetMImage(index);
        var img = mi?.Image;
        if (img == null) continue;
        items.Add((index, new Bitmap(img), null));
    }
    lib.Close();
    var colW = new int[cols]; var rowH = new List<int>();
    for (var i = 0; i < items.Count; i++) { var c = i % cols; var r = i / cols; if (r >= rowH.Count) rowH.Add(0); colW[c] = Math.Max(colW[c], items[i].bmp.Width * scale + pad * 2); rowH[r] = Math.Max(rowH[r], items[i].bmp.Height * scale + pad * 2 + 13); }
    using var sheet = new Bitmap(colW.Sum(), rowH.Sum() + 4);
    using (var g = Graphics.FromImage(sheet))
    {
        g.Clear(Color.FromArgb(255, 24, 24, 28));
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        using var font = new Font("Consolas", 9f);
        using var yellow = new SolidBrush(Color.Yellow);
        using var red = new Pen(Color.Red, 1f);
        var colX = new int[cols]; int acc = 0; for (var c = 0; c < cols; c++) { colX[c] = acc; acc += colW[c]; }
        var rowY = new int[rowH.Count]; acc = 0; for (var r = 0; r < rowH.Count; r++) { rowY[r] = acc; acc += rowH[r]; }
        for (var i = 0; i < items.Count; i++)
        {
            var c = i % cols; var r = i / cols;
            int ox = colX[c] + pad, oy = rowY[r] + pad + 13;
            g.DrawString(items[i].index.ToString(), font, yellow, colX[c] + pad, rowY[r] + pad - 2);
            g.DrawImage(items[i].bmp, ox, oy, items[i].bmp.Width * scale, items[i].bmp.Height * scale);
            if (byIndex.TryGetValue(items[i].index, out var blist))
                foreach (var b in blist)
                    g.DrawRectangle(red, ox + b.x * scale, oy + b.y * scale, b.w * scale, b.h * scale);
        }
    }
    sheet.Save(Arg("out", "boxes.png"), ImageFormat.Png);
    Console.WriteLine($"saved boxes.png {sheet.Width}x{sheet.Height} items={items.Count}");
    foreach (var it in items) it.bmp.Dispose();
    return 0;
}

Console.Error.WriteLine("commands: info | dump | export | replace | localize | sheets");
return 1;

static Bitmap RenderEntry(MLibraryV2.MImage mi, LocalizeEntry entry)
{
    var src = mi.Image;
    if (src == null) return null;
    var w = mi.Width; var h = mi.Height;
    if (w < 2 || h < 2) return null;
    var bright = entry.state == 1 ? 1.12 : entry.state == 2 ? 0.82 : 1.0;
    var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(bmp))
    {
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        var style = entry.style ?? "button";
        if (style == "button")
        {
            g.DrawImage(src, 0, 0, w, h);
            InpaintCenter(bmp);
        }
        DrawText(g, w, h, entry.text, style, bright, entry.state == 2);
    }
    return bmp;
}

static void InpaintCenter(Bitmap bmp)
{
    int w = bmp.Width, h = bmp.Height;
    int margin = w >= 76 ? 9 : w >= 48 ? 11 : 7;
    int top = 4, bottom = h - 5;
    for (int y = top; y <= bottom; y++)
    {
        var left = bmp.GetPixel(margin - 2, y);
        var right = bmp.GetPixel(w - margin + 1, y);
        for (int x = margin - 1; x < w - margin + 1; x++)
        {
            float t = (x - (margin - 1)) / (float)Math.Max(1, (w - margin + 1) - (margin - 1));
            var c = Color.FromArgb(
                (int)(left.A + (right.A - left.A) * t),
                (int)(left.R + (right.R - left.R) * t),
                (int)(left.G + (right.G - left.G) * t),
                (int)(left.B + (right.B - left.B) * t));
            bmp.SetPixel(x, y, c);
        }
    }
}

static void DrawText(Graphics g, int w, int h, string text, string style, double bright, bool pressed)
{
    bool tag = style == "tag";
    bool label = style == "label";
    var fontName = "Microsoft YaHei";
    int maxSize = Math.Min(h - 2, tag ? 18 : 20);
    Font font = null;
    for (int size = maxSize; size >= 8; size--)
    {
        var f = new Font(fontName, size, FontStyle.Bold, GraphicsUnit.Pixel);
        var sz = g.MeasureString(text, f);
        var maxW = tag ? w : label ? w - 2 : w - 10;
        if (sz.Width <= maxW && sz.Height <= h - 2) { font = f; break; }
        f.Dispose();
    }
    if (font == null) font = new Font(fontName, 9, FontStyle.Bold, GraphicsUnit.Pixel);

    using var path = new System.Drawing.Drawing2D.GraphicsPath();
    path.AddString(text, font.FontFamily, (int)FontStyle.Bold, font.Size, new PointF(0, 0), StringFormat.GenericDefault);
    var bounds = path.GetBounds();
    using (var m = new System.Drawing.Drawing2D.Matrix())
    {
        m.Translate((w - bounds.Width) / 2f - bounds.X, (h - bounds.Height) / 2f - bounds.Y + (pressed ? 0.5f : 0f));
        path.Transform(m);
    }

    Color top, bottom, outline, shadow;
    if (tag)
    {
        top = Color.FromArgb(250, 250, 248);
        bottom = Color.FromArgb(205, 205, 200);
        outline = Color.FromArgb(200, 20, 20, 20);
        shadow = Color.FromArgb(140, 0, 0, 0);
    }
    else if (label)
    {
        top = Scale(Color.FromArgb(255, 255, 255, 255), bright);
        bottom = Scale(Color.FromArgb(255, 170, 168, 160), bright);
        outline = Scale(Color.FromArgb(255, 45, 38, 30), bright);
        shadow = Color.FromArgb(150, 10, 5, 0);
    }
    else
    {
        top = Scale(Color.FromArgb(255, 255, 248, 214), bright);
        bottom = Scale(Color.FromArgb(255, 224, 176, 84), bright);
        outline = Scale(Color.FromArgb(255, 92, 58, 20), bright);
        shadow = Color.FromArgb(140, 20, 10, 0);
    }

    using (var shadowBrush = new SolidBrush(shadow))
    using (var shadowPath = (System.Drawing.Drawing2D.GraphicsPath)path.Clone())
    using (var sm = new System.Drawing.Drawing2D.Matrix())
    {
        sm.Translate(1.3f, 1.3f);
        shadowPath.Transform(sm);
        g.FillPath(shadowBrush, shadowPath);
    }
    using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(bounds, top, bottom, 90f))
    {
        g.FillPath(brush, path);
        if (!tag)
        {
            using var pen = new Pen(outline, label ? 1.2f : 1.0f);
            g.DrawPath(pen, path);
        }
    }
    font.Dispose();
}

static Color Scale(Color c, double factor)
{
    return Color.FromArgb(c.A,
        Math.Min(255, (int)(c.R * factor)),
        Math.Min(255, (int)(c.G * factor)),
        Math.Min(255, (int)(c.B * factor)));
}

static Bitmap RenderRectEntry(MLibraryV2.MImage mi, LocalizeEntry entry)
{
    var src = mi.Image;
    if (src == null) return null;
    var bmp = new Bitmap(mi.Width, mi.Height, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(bmp))
    {
        g.DrawImage(src, 0, 0);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        if (!string.Equals(entry.style, "tab", StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(entry.fill, "texture", StringComparison.OrdinalIgnoreCase))
                InpaintTexture(bmp, entry.x, entry.y, entry.w, entry.h, entry.fx, entry.fy);
            else if (string.Equals(entry.fill, "flat", StringComparison.OrdinalIgnoreCase))
                InpaintRect(bmp, entry.x, entry.y, entry.w, entry.h);
            else if (string.Equals(entry.fill, "copyup", StringComparison.OrdinalIgnoreCase))
                InpaintCopyUp(bmp, entry.x, entry.y, entry.w, entry.h, entry.fy);
            else
                InpaintAuto(bmp, entry.x, entry.y, entry.w, entry.h);
        }
        var bright = entry.state == 1 ? 1.12 : entry.state == 2 ? 0.82 : 1.0;
        int dx = entry.dw > 0 ? entry.dx : entry.x;
        int dy = entry.dh > 0 ? entry.dy : entry.y;
        int dw = entry.dw > 0 ? entry.dw : entry.w;
        int dh = entry.dh > 0 ? entry.dh : entry.h;
        DrawTextRect(g, new Rectangle(dx, dy, dw, dh), entry.text, entry.style ?? "label", bright, entry.size);
    }
    return bmp;
}

static void InpaintTexture(Bitmap bmp, int x, int y, int w, int h, int fx, int fy)
{
    for (int row = 0; row < h; row++)
        for (int col = 0; col < w; col++)
        {
            int dx = x + col, dy = y + row;
            if (dx < 0 || dy < 0 || dx >= bmp.Width || dy >= bmp.Height) continue;
            int sx = fx + col, sy = fy + row;
            sx = Math.Max(0, Math.Min(bmp.Width - 1, sx));
            sy = Math.Max(0, Math.Min(bmp.Height - 1, sy));
            bmp.SetPixel(dx, dy, bmp.GetPixel(sx, sy));
        }
}

static void InpaintRect(Bitmap bmp, int x, int y, int w, int h)
{
    int width = bmp.Width;
    for (int row = y; row < y + h && row < bmp.Height; row++)
    {
        Color fill = SampleBackground(bmp, row, x, y, w, h);
        for (int col = x; col < x + w && col < bmp.Width; col++)
            bmp.SetPixel(col, row, fill);
    }
}

static Color SampleBackground(Bitmap bmp, int row, int x, int y, int w, int h)
{
    var candidates = new List<Color>();
    for (int d = 5; d <= 70; d += 5)
    {
        AddCandidate(x - d);
        AddCandidate(x + w + d);
    }
    void AddCandidate(int sx)
    {
        if (sx < 1 || sx >= bmp.Width - 1) return;
        int variance = 0;
        var c = bmp.GetPixel(sx, row);
        for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                var n = bmp.GetPixel(Math.Max(0, Math.Min(bmp.Width - 1, sx + dx)), Math.Max(0, Math.Min(bmp.Height - 1, row + dy)));
                variance += Math.Abs(n.R - c.R) + Math.Abs(n.G - c.G) + Math.Abs(n.B - c.B);
            }
        if (variance < 40) candidates.Add(c);
    }
    if (candidates.Count == 0) return bmp.GetPixel(Math.Min(bmp.Width - 1, x + w + 8), row);
    return Color.FromArgb(
        (int)candidates.Average(c => (int)c.A),
        (int)candidates.Average(c => (int)c.R),
        (int)candidates.Average(c => (int)c.G),
        (int)candidates.Average(c => (int)c.B));
}

static Color SampleMedian(Bitmap bmp, int x, int row, int span)
{
    var list = new List<Color>();
    for (var d = 0; d < span; d++)
    {
        var sx = x + (x < bmp.Width / 2 ? -d : d);
        if (sx < 0 || sx >= bmp.Width || row < 0 || row >= bmp.Height) continue;
        list.Add(bmp.GetPixel(sx, row));
    }
    if (list.Count == 0) return Color.Transparent;
    list.Sort((a, b) => (a.A + a.R + a.G + a.B).CompareTo(b.A + b.R + b.G + b.B));
    return list[list.Count / 2];
}

static Color SafePixel(Bitmap bmp, int x, int y)
{
    if (x < 0 || y < 0 || x >= bmp.Width || y >= bmp.Height) return Color.Transparent;
    return bmp.GetPixel(x, y);
}

static Color LerpColor(Color a, Color b, float t)
{
    return Color.FromArgb(
        (int)(a.A + (b.A - a.A) * t),
        (int)(a.R + (b.R - a.R) * t),
        (int)(a.G + (b.G - a.G) * t),
        (int)(a.B + (b.B - a.B) * t));
}

static void InpaintAuto(Bitmap bmp, int x, int y, int w, int h)
{
    int W = bmp.Width, H = bmp.Height;
    x = Math.Max(0, x); y = Math.Max(0, y);
    w = Math.Min(w, W - x); h = Math.Min(h, H - y);
    if (w <= 0 || h <= 0) return;
    var px = new Color[w, h];
    for (var r = 0; r < h; r++)
        for (var c = 0; c < w; c++)
        {
            int gx = x + c, gy = y + r;
            var left = SafePixel(bmp, x - 1, gy);
            var right = SafePixel(bmp, x + w, gy);
            var top = SafePixel(bmp, gx, y - 1);
            var bottom = SafePixel(bmp, gx, y + h);
            float tx = (c + 1f) / (w + 1f), ty = (r + 1f) / (h + 1f);
            px[c, r] = LerpColor(LerpColor(left, right, tx), LerpColor(top, bottom, ty), 0.5f);
        }
    for (var it = 0; it < 240; it++)
        for (var r = 0; r < h; r++)
            for (var c = 0; c < w; c++)
            {
                var up = r > 0 ? px[c, r - 1] : SafePixel(bmp, x + c, y - 1);
                var down = r < h - 1 ? px[c, r + 1] : SafePixel(bmp, x + c, y + h);
                var lf = c > 0 ? px[c - 1, r] : SafePixel(bmp, x - 1, y + r);
                var rt = c < w - 1 ? px[c + 1, r] : SafePixel(bmp, x + w, y + r);
                px[c, r] = Color.FromArgb(
                    (up.A + down.A + lf.A + rt.A) / 4,
                    (up.R + down.R + lf.R + rt.R) / 4,
                    (up.G + down.G + lf.G + rt.G) / 4,
                    (up.B + down.B + lf.B + rt.B) / 4);
            }
    for (var r = 0; r < h; r++)
        for (var c = 0; c < w; c++)
            bmp.SetPixel(x + c, y + r, px[c, r]);
}

static void InpaintCopyUp(Bitmap bmp, int x, int y, int w, int h, int srcY)
{
    for (int row = 0; row < h; row++)
    {
        int dy = y + row, sy = srcY + row;
        if (dy < 0 || dy >= bmp.Height || sy < 0 || sy >= bmp.Height) continue;
        for (int col = 0; col < w; col++)
        {
            int dx = x + col;
            if (dx < 0 || dx >= bmp.Width) continue;
            bmp.SetPixel(dx, dy, bmp.GetPixel(Math.Max(0, Math.Min(bmp.Width - 1, dx)), sy));
        }
    }
}

static void DrawTextRect(Graphics g, Rectangle rect, string text, string style, double bright, int forceSize)
{
    bool tag = style == "tag";
    bool tab = style == "tab";
    bool label = style == "label";
    if (tab)
    {
        using var bg = new System.Drawing.Drawing2D.LinearGradientBrush(rect, Color.FromArgb(255, 108, 92, 58), Color.FromArgb(255, 28, 23, 15), 90f);
        g.FillRectangle(bg, rect);
        using var border = new Pen(Color.FromArgb(230, 196, 168, 96), 1f);
        g.DrawRectangle(border, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
        using var highlight = new Pen(Color.FromArgb(90, 255, 240, 190), 1f);
        g.DrawLine(highlight, rect.X + 1, rect.Y + 1, rect.Right - 2, rect.Y + 1);
    }
    var lines = (text ?? "").Split('|');
    int n = Math.Max(1, lines.Length);
    var fontName = "Microsoft YaHei";
    int slotH = Math.Max(1, rect.Height / n);
    Font font = null;
    if (forceSize > 0)
        font = new Font(fontName, forceSize, FontStyle.Bold, GraphicsUnit.Pixel);
    else
    {
        for (int size = Math.Min(slotH, 20); size >= 7; size--)
        {
            var f = new Font(fontName, size, FontStyle.Bold, GraphicsUnit.Pixel);
            bool fits = true;
            foreach (var line in lines)
            {
                var sz = g.MeasureString(line, f);
                if (sz.Width > rect.Width - 2 || sz.Height > slotH) { fits = false; break; }
            }
            if (fits) { font = f; break; }
            f.Dispose();
        }
        if (font == null) font = new Font(fontName, Math.Max(7, Math.Min(9, slotH - 1)), FontStyle.Bold, GraphicsUnit.Pixel);
    }
    Color top, bottom, outline, shadow;
    if (tag)
    {
        top = Color.FromArgb(250, 250, 248); bottom = Color.FromArgb(205, 205, 200); outline = Color.FromArgb(200, 20, 20, 20); shadow = Color.FromArgb(120, 0, 0, 0);
    }
    else
    {
        top = Scale(Color.FromArgb(255, 255, 250, 225), bright);
        bottom = Scale(Color.FromArgb(255, 222, 180, 96), bright);
        outline = Scale(Color.FromArgb(255, 60, 40, 15), bright);
        shadow = Color.FromArgb(130, 15, 8, 0);
    }
    for (int li = 0; li < n; li++)
    {
        var line = lines[li];
        if (line.Length == 0) continue;
        using var path = new System.Drawing.Drawing2D.GraphicsPath();
        path.AddString(line, font.FontFamily, (int)FontStyle.Bold, font.Size, new PointF(0, 0), StringFormat.GenericDefault);
        var bounds = path.GetBounds();
        using (var m = new System.Drawing.Drawing2D.Matrix())
        {
            m.Translate(rect.X + (rect.Width - bounds.Width) / 2f - bounds.X, rect.Y + li * slotH + (slotH - bounds.Height) / 2f - bounds.Y);
            path.Transform(m);
        }
        Color lineTop = top, lineBottom = bottom;
        using (var shadowBrush = new SolidBrush(shadow))
        using (var shadowPath = (System.Drawing.Drawing2D.GraphicsPath)path.Clone())
        using (var sm = new System.Drawing.Drawing2D.Matrix())
        {
            sm.Translate(1f, 1f);
            shadowPath.Transform(sm);
            g.FillPath(shadowBrush, shadowPath);
        }
        using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(bounds, lineTop, lineBottom, 90f))
        using (var pen = new Pen(outline, 0.9f))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }
    }
    font.Dispose();
}

class LocalizeEntry
{
    public int index { get; set; }
    public string text { get; set; }
    public string style { get; set; }
    public int state { get; set; }
    public int x { get; set; }
    public int y { get; set; }
    public int w { get; set; }
    public int h { get; set; }
    public string fill { get; set; }
    public int size { get; set; }
    public int dx { get; set; }
    public int dy { get; set; }
    public int dw { get; set; }
    public int dh { get; set; }
    public int fx { get; set; }
    public int fy { get; set; }
}

class CropEntry
{
    public int index { get; set; }
    public int x { get; set; }
    public int y { get; set; }
    public int w { get; set; }
    public int h { get; set; }
    public string label { get; set; }
}
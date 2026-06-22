using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace TheVault.WinForms;

/// <summary>
/// Encodes/decodes the explorer icons stored in <see cref="UiStateStore"/> (Base64 PNG), builds the
/// small/large <see cref="ImageList"/>s the explorer list binds to, and resolves the image key for a
/// vault entry. Shared by <see cref="MainForm"/> and <see cref="AppSettingsDialog"/>.
/// </summary>
internal static class FileIconCatalog
{
    /// <summary>Image-list key used for directory entries.</summary>
    internal const string FolderKey = "<dir>";

    /// <summary>Image-list key used for files without a per-extension icon. Angle brackets can never be
    /// a real extension, so these sentinel keys cannot collide with one.</summary>
    internal const string GenericKey = "<file>";

    private const int IconCanvas = 48;

    /// <summary>Scales <paramref name="image"/> to fit a 48x48 transparent canvas (preserving aspect
    /// ratio, centered) and returns it as a Base64-encoded PNG.</summary>
    public static string Encode(Image image)
    {
        ArgumentNullException.ThrowIfNull(image);

        using Bitmap canvas = new Bitmap(IconCanvas, IconCanvas, PixelFormat.Format32bppArgb);
        using (Graphics graphics = Graphics.FromImage(canvas))
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.SmoothingMode = SmoothingMode.HighQuality;

            double scale = Math.Min((double)IconCanvas / image.Width, (double)IconCanvas / image.Height);
            scale = Math.Min(scale, 1.0);
            int width = Math.Max(1, (int)Math.Round(image.Width * scale));
            int height = Math.Max(1, (int)Math.Round(image.Height * scale));
            int x = (IconCanvas - width) / 2;
            int y = (IconCanvas - height) / 2;
            graphics.DrawImage(image, x, y, width, height);
        }

        using MemoryStream stream = new MemoryStream();
        canvas.Save(stream, ImageFormat.Png);
        return Convert.ToBase64String(stream.ToArray());
    }

    /// <summary>Decodes a Base64-encoded PNG; returns <c>null</c> for null/blank/invalid input.</summary>
    public static Image? TryDecode(string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64))
        {
            return null;
        }

        try
        {
            byte[] bytes = Convert.FromBase64String(base64);
            using MemoryStream stream = new MemoryStream(bytes);
            // Copy into a standalone bitmap so the backing stream can be disposed immediately.
            using Image decoded = Image.FromStream(stream);
            return new Bitmap(decoded);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Loads an icon from a file on disk (.png/.bmp/.jpg/.gif or .ico).</summary>
    public static Image LoadFromFile(string path)
    {
        if (string.Equals(Path.GetExtension(path), ".ico", StringComparison.OrdinalIgnoreCase))
        {
            using Icon icon = new Icon(path);
            return icon.ToBitmap();
        }

        using Image loaded = Image.FromFile(path);
        return new Bitmap(loaded);
    }

    /// <summary>(Re)builds the small and large image lists from the persisted icon settings. Both lists
    /// share the same keys (per-extension, plus <see cref="FolderKey"/>/<see cref="GenericKey"/>), so a
    /// single <see cref="ListViewItem.ImageKey"/> works in every view mode.</summary>
    public static void BuildImageLists(ImageList small, ImageList large)
    {
        ArgumentNullException.ThrowIfNull(small);
        ArgumentNullException.ThrowIfNull(large);

        small.ImageSize = new Size(16, 16);
        large.ImageSize = new Size(48, 48);
        small.ColorDepth = ColorDepth.Depth32Bit;
        large.ColorDepth = ColorDepth.Depth32Bit;
        small.Images.Clear();
        large.Images.Clear();

        UiStateStore store = UiStateStore.Instance;

        // The images must NOT be disposed here: an ImageList only realizes (copies) them into its native
        // handle the first time that handle is created, which happens later when the bound ListView is
        // shown. Disposing earlier leaves the list referencing freed bitmaps and crashes handle creation.
        // The references are released (and GC'd) on the next Clear().
        AddToBoth(small, large, FolderKey, TryDecode(store.FolderIcon) ?? CreateDefaultFolderIcon());
        AddToBoth(small, large, GenericKey, TryDecode(store.GenericFileIcon) ?? CreateDefaultFileIcon());

        foreach (KeyValuePair<string, string> pair in store.GetFileTypeIcons())
        {
            Image? icon = TryDecode(pair.Value);
            if (icon is not null)
            {
                AddToBoth(small, large, pair.Key, icon);
            }
        }
    }

    /// <summary>Resolves the image key for a vault entry: the folder key for directories, the matching
    /// per-extension key when one is registered, otherwise the generic-file key.</summary>
    public static string ResolveImageKey(VaultEntryView entry, ImageList imageList)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(imageList);

        if (string.Equals(entry.Type, "dir", StringComparison.OrdinalIgnoreCase))
        {
            return FolderKey;
        }

        string extension = UiStateStore.NormalizeExtension(Path.GetExtension(entry.Name));
        return extension.Length > 1 && imageList.Images.ContainsKey(extension) ? extension : GenericKey;
    }

    private static void AddToBoth(ImageList small, ImageList large, string key, Image image)
    {
        // The image lists rescale the supplied bitmap to their own ImageSize automatically.
        small.Images.Add(key, image);
        large.Images.Add(key, image);
    }

    private static Bitmap CreateDefaultFolderIcon()
    {
        Bitmap bitmap = new Bitmap(IconCanvas, IconCanvas, PixelFormat.Format32bppArgb);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;

        using Brush body = new SolidBrush(Color.FromArgb(255, 226, 178, 74));
        using Brush tab = new SolidBrush(Color.FromArgb(255, 209, 160, 58));
        using Pen outline = new Pen(Color.FromArgb(255, 158, 117, 30), 2f);

        graphics.FillRectangle(tab, 6, 12, 18, 8);
        Rectangle bodyRect = new Rectangle(6, 16, 36, 24);
        graphics.FillRectangle(body, bodyRect);
        graphics.DrawRectangle(outline, bodyRect);
        return bitmap;
    }

    private static Bitmap CreateDefaultFileIcon()
    {
        Bitmap bitmap = new Bitmap(IconCanvas, IconCanvas, PixelFormat.Format32bppArgb);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;

        using Brush body = new SolidBrush(Color.FromArgb(255, 245, 245, 245));
        using Brush fold = new SolidBrush(Color.FromArgb(255, 205, 205, 205));
        using Pen outline = new Pen(Color.FromArgb(255, 140, 140, 140), 2f);
        using Pen lines = new Pen(Color.FromArgb(255, 175, 175, 175), 2f);

        Point[] sheet =
        {
            new Point(12, 6),
            new Point(30, 6),
            new Point(38, 14),
            new Point(38, 42),
            new Point(12, 42)
        };
        graphics.FillPolygon(body, sheet);
        graphics.DrawPolygon(outline, sheet);
        graphics.FillPolygon(fold, new[] { new Point(30, 6), new Point(38, 14), new Point(30, 14) });

        for (int y = 20; y <= 36; y += 6)
        {
            graphics.DrawLine(lines, 17, y, 33, y);
        }

        return bitmap;
    }
}

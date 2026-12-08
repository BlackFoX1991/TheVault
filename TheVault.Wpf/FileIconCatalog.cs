using System.Windows.Media.Imaging;

namespace TheVault.Wpf;

internal static class FileIconCatalog
{
    private const int CanvasSize = 48;

    internal static string EncodeFile(string path)
    {
        using var input = File.OpenRead(path);
        var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        BitmapFrame image = decoder is IconBitmapDecoder
            ? decoder.Frames.MinBy(frame => Math.Abs(Math.Max(frame.PixelWidth, frame.PixelHeight) - CanvasSize))!
            : decoder.Frames[0];
        double scale = Math.Min(1, (double)CanvasSize / Math.Max(image.PixelWidth, image.PixelHeight));
        int width = Math.Max(1, (int)Math.Round(image.PixelWidth * scale));
        int height = Math.Max(1, (int)Math.Round(image.PixelHeight * scale));

        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (DrawingContext drawing = visual.RenderOpen())
            drawing.DrawImage(image, new Rect((CanvasSize - width) / 2, (CanvasSize - height) / 2, width, height));

        var canvas = new RenderTargetBitmap(CanvasSize, CanvasSize, 96, 96, PixelFormats.Pbgra32);
        canvas.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(canvas));
        using var output = new MemoryStream();
        encoder.Save(output);
        return Convert.ToBase64String(output.ToArray());
    }
}

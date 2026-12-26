using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace OpalShell.Platform;

/// <summary>Reads a picture file with Windows' own decoders.</summary>
public static class ImageFile
{
    const int MaxBytes = 16 << 20, MaxSide = 4096, Sample = 128;

    /// <summary>
    /// The picture as a square icon. Its transparent border is trimmed, so pictures with different borders come out the
    /// same size. Slow: call it from ShellWorker.
    /// </summary>
    /// <exception cref="IOException">The file can't be read as a picture.</exception>
    public static IconImage Load(string path, int size)
    {
        if (new FileInfo(path).Length > MaxBytes) throw new IOException("The picture's file is larger than 16 MB.");
        byte[] file = File.ReadAllBytes(path);
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            stream.WriteAsync(file.AsBuffer()).AsTask().GetAwaiter().GetResult();
            stream.Seek(0);
            BitmapDecoder decoder = BitmapDecoder.CreateAsync(stream).AsTask().GetAwaiter().GetResult();
            BitmapFrame frame = decoder.GetFrameAsync(0).AsTask().GetAwaiter().GetResult();
            for (uint i = 1; i < decoder.FrameCount; i++) // an .ico holds several sizes
                if (decoder.GetFrameAsync(i).AsTask().GetAwaiter().GetResult() is var other && other.PixelWidth > frame.PixelWidth) frame = other;
            if (frame.PixelWidth is 0 or > MaxSide || frame.PixelHeight is 0 or > MaxSide) throw new IOException($"The picture is larger than {MaxSide} x {MaxSide} pixels.");

            // Find the visible part in a small copy, then draw only that part at the size needed.
            // Oriented: a photo taken with the camera on its side is turned upright.
            double longest = Math.Max(frame.PixelWidth, frame.PixelHeight), width = frame.OrientedPixelWidth / longest, height = frame.OrientedPixelHeight / longest;
            int w = Math.Max(1, (int)(Sample * width)), h = Math.Max(1, (int)(Sample * height));
            var (left, top, right, bottom) = Visible(Pixels(frame, w, h, 0, 0, w, h), w, h);
            double part = Math.Max(right - left, bottom - top) / (double)Sample * 1.04; // a little room for soft edges
            int fullWidth = Math.Max(1, (int)Math.Round(size / part * width)), fullHeight = Math.Max(1, (int)Math.Round(size / part * height));
            int x = (int)Math.Round((left + right) / 2.0 / w * fullWidth - size / 2.0), y = (int)Math.Round((top + bottom) / 2.0 / h * fullHeight - size / 2.0);

            int fromX = Math.Max(0, x), fromY = Math.Max(0, y), cutWidth = Math.Min(fullWidth, x + size) - fromX, cutHeight = Math.Min(fullHeight, y + size) - fromY;
            byte[] cut = Pixels(frame, fullWidth, fullHeight, fromX, fromY, cutWidth, cutHeight);
            var square = new byte[size * size * 4];
            for (int row = 0; row < cutHeight; row++)
                Array.Copy(cut, row * cutWidth * 4, square, ((row + fromY - y) * size + fromX - x) * 4, cutWidth * 4);
            return new IconImage(size, size, square);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException) { throw new IOException($"{Path.GetFileName(path)} is not a picture Windows can read.", ex); }
    }

    static byte[] Pixels(BitmapFrame frame, int width, int height, int x, int y, int cutWidth, int cutHeight)
    {
        bool turned = frame.OrientedPixelWidth != frame.PixelWidth; // Windows scales first, then turns, then cuts
        var transform = new BitmapTransform
        {
            ScaledWidth = (uint)(turned ? height : width), ScaledHeight = (uint)(turned ? width : height), InterpolationMode = BitmapInterpolationMode.Fant,
            Bounds = new BitmapBounds { X = (uint)x, Y = (uint)y, Width = (uint)cutWidth, Height = (uint)cutHeight },
        };
        return frame.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb)
            .AsTask().GetAwaiter().GetResult().DetachPixelData();
    }

    /// <summary>The box around everything at least half opaque, so faint shadows don't count.</summary>
    static (int Left, int Top, int Right, int Bottom) Visible(byte[] pixels, int width, int height)
    {
        int left = width, top = height, right = 0, bottom = 0;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (pixels[(y * width + x) * 4 + 3] >= 128)
                {
                    left = Math.Min(left, x); right = Math.Max(right, x + 1);
                    top = Math.Min(top, y); bottom = Math.Max(bottom, y + 1);
                }
        return right > left ? (left, top, right, bottom) : (0, 0, width, height);
    }
}

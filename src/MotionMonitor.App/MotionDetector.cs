using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace CctvMonitor.App;

internal sealed class MotionDetector
{
    private readonly Dictionary<string, RegionState> _references = new(StringComparer.Ordinal);

    public MotionResult Update(string regionName, Bitmap currentFrame, int sensitivity)
    {
        var current = ReadFrame(currentFrame);
        if (!_references.TryGetValue(regionName, out var state) ||
            state.Frame.Width != current.Width ||
            state.Frame.Height != current.Height)
        {
            _references[regionName] = new RegionState(current, new MotionDetectionState());
            return MotionResult.None;
        }

        if (state.DetectionState.IsSuppressionActive)
        {
            state.DetectionState.Filter(MotionResult.None);
            _references[regionName] = new RegionState(current, state.DetectionState);
            return MotionResult.None;
        }

        var result = MotionFrameComparer.Compare(
            state.Frame.Pixels,
            current.Pixels,
            current.Width,
            current.Height,
            current.PixelStepX,
            current.PixelStepY,
            sensitivity,
            currentFrame.Width,
            currentFrame.Height);
        result = state.DetectionState.Filter(result);
        _references[regionName] = new RegionState(current, state.DetectionState);
        return result;
    }

    public void Reset() => _references.Clear();

    public static Bitmap DrawMotionBounds(Bitmap source, Rectangle bounds)
    {
        var annotated = (Bitmap)source.Clone();
        try
        {
            using var graphics = Graphics.FromImage(annotated);
            using var pen = new Pen(Color.Red, 4);
            using var brush = new SolidBrush(Color.Red);
            using var textBrush = new SolidBrush(Color.White);
            graphics.DrawRectangle(pen, bounds);
            var labelWidth = Math.Min(90, annotated.Width);
            var labelHeight = Math.Min(22, annotated.Height);
            var labelBounds = new Rectangle(
                Math.Clamp(bounds.Left, 0, Math.Max(0, annotated.Width - labelWidth)),
                Math.Clamp(bounds.Top - labelHeight, 0, Math.Max(0, annotated.Height - labelHeight)),
                labelWidth,
                labelHeight);
            graphics.FillRectangle(brush, labelBounds);
            graphics.DrawString("Motion", SystemFonts.MessageBoxFont ?? SystemFonts.DefaultFont, textBrush, labelBounds.X + 4, labelBounds.Y + 2);
            return annotated;
        }
        catch
        {
            annotated.Dispose();
            throw;
        }
    }

    private static FrameReference ReadFrame(Bitmap bitmap)
    {
        var stepX = Math.Max(1, bitmap.Width / 320);
        var stepY = Math.Max(1, bitmap.Height / 240);
        var sampleWidth = (bitmap.Width + stepX - 1) / stepX;
        var sampleHeight = (bitmap.Height + stepY - 1) / stepY;
        var pixels = new byte[sampleWidth * sampleHeight];
        var bitmapData = bitmap.LockBits(
            new Rectangle(0, 0, bitmap.Width, bitmap.Height),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb);
        try
        {
            var index = 0;
            for (var sampleY = 0; sampleY < sampleHeight; sampleY++)
            {
                var sourceY = sampleY * stepY;
                var rowPointer = IntPtr.Add(bitmapData.Scan0, sourceY * bitmapData.Stride);
                for (var sampleX = 0; sampleX < sampleWidth; sampleX++)
                {
                    var sourceX = sampleX * stepX;
                    var pixelPointer = IntPtr.Add(rowPointer, sourceX * 4);
                    var blue = Marshal.ReadByte(pixelPointer);
                    var green = Marshal.ReadByte(pixelPointer, 1);
                    var red = Marshal.ReadByte(pixelPointer, 2);
                    pixels[index++] = (byte)((red * 3 + green * 6 + blue) / 10);
                }
            }
        }
        finally
        {
            bitmap.UnlockBits(bitmapData);
        }

        return new FrameReference(sampleWidth, sampleHeight, stepX, stepY, pixels);
    }

    private sealed record RegionState(
        FrameReference Frame,
        MotionDetectionState DetectionState);

    private sealed record FrameReference(
        int Width,
        int Height,
        int PixelStepX,
        int PixelStepY,
        byte[] Pixels);
}

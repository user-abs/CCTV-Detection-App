using System.Drawing;

namespace CctvMonitor.App;

internal static class MotionFrameComparer
{
    public static MotionResult Compare(
        byte[] previousPixels,
        byte[] currentPixels,
        int width,
        int height,
        int pixelStepX,
        int pixelStepY,
        int sensitivity,
        int sourceWidth,
        int sourceHeight)
    {
        var sensitivityValue = Math.Clamp(sensitivity, 1, 100);
        var pixelDifferenceThreshold = 80f - sensitivityValue * 0.65f;
        var minimumChangedPercent = 4.5f - sensitivityValue * 0.043f;
        var changedPixels = 0;
        var minX = width;
        var minY = height;
        var maxX = -1;
        var maxY = -1;

        for (var index = 0; index < currentPixels.Length; index++)
        {
            if (Math.Abs(currentPixels[index] - previousPixels[index]) < pixelDifferenceThreshold)
            {
                continue;
            }

            changedPixels++;
            var x = index % width;
            var y = index / width;
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        var changedPercent = changedPixels * 100f / currentPixels.Length;
        if (changedPercent < minimumChangedPercent)
        {
            return MotionResult.None;
        }

        var bounds = Rectangle.FromLTRB(
            minX * pixelStepX,
            minY * pixelStepY,
            Math.Min(sourceWidth, (maxX + 1) * pixelStepX),
            Math.Min(sourceHeight, (maxY + 1) * pixelStepY));
        return new MotionResult(true, changedPercent, bounds);
    }
}

internal sealed record MotionResult(bool Detected, float ChangedPercent, Rectangle Bounds)
{
    public static MotionResult None { get; } = new(false, 0, Rectangle.Empty);
}

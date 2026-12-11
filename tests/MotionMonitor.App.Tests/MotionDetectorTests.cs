using System.Drawing;
using CctvMonitor.App;
using Xunit;

namespace CctvMonitor.App.Tests;

public sealed class MotionDetectorTests
{
    [Fact]
    public void EqualFramesDoNotTriggerMotion()
    {
        var frame = CreateFrame(0);

        var result = Compare(frame, frame);

        Assert.False(result.Detected);
    }

    [Fact]
    public void LargeChangedRegionTriggersMotion()
    {
        var firstFrame = CreateFrame(0);
        var secondFrame = CreateFrame(0);
        for (var y = 20; y < 60; y++)
        {
            for (var x = 40; x < 80; x++)
            {
                secondFrame[y * Width + x] = 255;
            }
        }

        var result = Compare(firstFrame, secondFrame);

        Assert.True(result.Detected);
        Assert.True(result.ChangedPercent > 1);
        Assert.False(result.Bounds.IsEmpty);
    }

    [Fact]
    public void TinyChangedRegionDoesNotTriggerMotion()
    {
        var firstFrame = CreateFrame(0);
        var secondFrame = CreateFrame(0);
        secondFrame[20 * Width + 40] = 255;
        secondFrame[20 * Width + 41] = 255;
        secondFrame[21 * Width + 40] = 255;
        secondFrame[21 * Width + 41] = 255;

        var result = Compare(firstFrame, secondFrame);

        Assert.False(result.Detected);
    }

    [Fact]
    public void StreamRefreshSuppressesTwoFollowingFrames()
    {
        var state = new MotionDetectionState();
        var refresh = new MotionResult(true, 70f, Rectangle.Empty);
        var normalMotion = new MotionResult(true, 10f, Rectangle.Empty);

        Assert.False(state.Filter(refresh).Detected);
        Assert.False(state.Filter(normalMotion).Detected);
        Assert.False(state.Filter(normalMotion).Detected);
        Assert.True(state.Filter(normalMotion).Detected);
    }

    private const int Width = 120;
    private const int Height = 80;

    private static byte[] CreateFrame(byte value) => Enumerable.Repeat(value, Width * Height).ToArray();

    private static MotionResult Compare(byte[] previous, byte[] current) =>
        MotionFrameComparer.Compare(previous, current, Width, Height, 1, 1, 50, Width, Height);
}

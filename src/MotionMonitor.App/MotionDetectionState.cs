namespace CctvMonitor.App;

internal sealed class MotionDetectionState
{
    private const float StreamRefreshThresholdPercent = 70f;
    private const int StabilizationFrames = 2;

    private int _suppressionFramesRemaining;

    public bool IsSuppressionActive => _suppressionFramesRemaining > 0;

    public MotionResult Filter(MotionResult result)
    {
        if (_suppressionFramesRemaining > 0)
        {
            _suppressionFramesRemaining--;
            return MotionResult.None;
        }

        if (result.ChangedPercent >= StreamRefreshThresholdPercent)
        {
            _suppressionFramesRemaining = StabilizationFrames;
            return MotionResult.None;
        }

        return result;
    }

    public void Reset() => _suppressionFramesRemaining = 0;
}

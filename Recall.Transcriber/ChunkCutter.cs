namespace Recall.Transcriber;

public static class ChunkCutter
{
    public const int FrameSamples = 320;

    private const double QuietRms = 0.003;

    /// <summary>
    /// A frame under <see cref="QuietRms"/> is quiet. So is a frame within 6 dB of the quietest frame of the span and 6 dB under its
    /// loudest, so a mic's noise floor counts as a pause, and audio of even loudness has none.
    /// </summary>
    private const double SixDecibels = 2;

    public static int CutLength(ReadOnlySpan<float> window, int maxSamples)
    {
        if (window.Length <= maxSamples)
            return window.Length;

        var floor = double.MaxValue;
        var loudest = 0.0;
        for (var frame = maxSamples / 2; frame + FrameSamples <= maxSamples; frame += FrameSamples)
        {
            var rms = Rms(window.Slice(frame, FrameSamples));
            floor = Math.Min(floor, rms);
            loudest = Math.Max(loudest, rms);
        }

        var quiet = Math.Max(QuietRms, Math.Min(floor * SixDecibels, loudest / SixDecibels));

        var bestStart = -1;
        var bestLength = 0;
        var runStart = -1;
        for (var frame = maxSamples / 2; frame + FrameSamples <= maxSamples; frame += FrameSamples)
        {
            if (Rms(window.Slice(frame, FrameSamples)) < quiet)
            {
                if (runStart < 0)
                    runStart = frame;

                var length = frame + FrameSamples - runStart;
                if (length > bestLength)
                {
                    bestStart = runStart;
                    bestLength = length;
                }
            }
            else
            {
                runStart = -1;
            }
        }

        return bestStart < 0 ? maxSamples : bestStart + bestLength / 2;
    }

    private static double Rms(ReadOnlySpan<float> frame)
    {
        double sum = 0;
        foreach (var sample in frame)
            sum += sample * sample;

        return Math.Sqrt(sum / frame.Length);
    }
}

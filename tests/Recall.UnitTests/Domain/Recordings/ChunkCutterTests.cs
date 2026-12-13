namespace Recall.UnitTests.Domain.Recordings;

using Recall.Transcriber;
using Shouldly;

public class ChunkCutterTests
{
    private const int Max = 16_000;

    private static float[] Speech(int length) => Enumerable.Repeat(0.5f, length).ToArray();

    [Test]
    public void a_window_that_fits_ends_at_its_end()
    {
        // Arrange
        var window = Speech(Max);

        // Act
        var cut = ChunkCutter.CutLength(window, Max);

        // Assert
        cut.ShouldBe(Max);
    }

    [Test]
    public void a_window_with_no_quiet_run_ends_at_the_limit()
    {
        // Arrange
        var window = Speech(Max + 1);

        // Act
        var cut = ChunkCutter.CutLength(window, Max);

        // Assert
        cut.ShouldBe(Max);
    }

    [Test]
    public void a_cut_falls_in_the_middle_of_the_longest_quiet_run()
    {
        // Arrange
        var window = Speech(Max + 1);
        Array.Clear(window, 12_800, 1_600);
        Array.Clear(window, 9_600, 320);

        // Act
        var cut = ChunkCutter.CutLength(window, Max);

        // Assert
        cut.ShouldBe(12_800 + 800);
    }

    [Test]
    public void a_cut_in_noise_above_the_fixed_floor_falls_between_words()
    {
        // Arrange: 20 s of 16 kHz audio with a noise floor of RMS 0.004, and 0.6 s words with 0.2 s pauses. The word at 20.0 s
        // runs from 19.7 s to 20.3 s.
        const int max = 20 * 16_000;
        const int firstWord = 8_000;
        const int word = 9_600;
        const int period = word + 3_200;
        var random = new Random(113);
        var window = new float[max + 1];
        for (var i = 0; i < window.Length; i++)
        {
            var noise = (float)(0.004 * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble()));
            var inWord = i >= firstWord && (i - firstWord) % period < word;
            window[i] = noise + (inWord ? 0.2f * MathF.Sin(2 * MathF.PI * 220 * i / 16_000) : 0);
        }

        // Act
        var cut = ChunkCutter.CutLength(window, max);

        // Assert
        ((cut - firstWord) % period).ShouldBeGreaterThanOrEqualTo(word);
    }

    [Test]
    public void a_quiet_run_before_the_last_half_is_not_a_cut()
    {
        // Arrange
        var window = Speech(Max + 1);
        Array.Clear(window, 0, 3_200);

        // Act
        var cut = ChunkCutter.CutLength(window, Max);

        // Assert
        cut.ShouldBe(Max);
    }
}

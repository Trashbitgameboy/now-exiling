using NowExiling;
using Xunit;

public class CorruptionTests
{
    private static readonly CorruptionArt Art = new(376, 640, 1, 7);

    private static int Covered(uint[] frame) => frame.Count(p => p >> 24 > 0);

    [Fact]
    public void Covers_edges_but_leaves_middle_readable()
    {
        Assert.True(Enumerable.Range(20, 600).Count(y => Art.Alpha(1, y) > 100) > 300);
        var middle = from y in Enumerable.Range(220, 200) from x in Enumerable.Range(130, 116) select Art.Alpha(x, y);
        Assert.True(middle.Average(a => a) < 40);
    }

    [Fact]
    public void Keeps_texts_and_buttons_free()
    {
        System.Drawing.Rectangle[] spared = [new(28, 40, 320, 36), new(0, 200, 376, 30), new(228, 560, 120, 80)];
        var art = new CorruptionArt(376, 640, 1, 7, spared);
        foreach (var area in spared)
            for (var y = area.Top; y < area.Bottom; y++)
                for (var x = area.Left; x < area.Right; x++) Assert.Equal(0, art.Alpha(x, y));
    }

    [Fact]
    public void Grows_from_nothing_to_full()
    {
        var frame = new uint[376 * 640];
        var steps = new List<int>();
        foreach (var growth in new[] { 0, 0.3f, 0.6f, 1 })
        {
            Art.Render(frame, growth);
            steps.Add(Covered(frame));
        }
        Assert.Equal(0, steps[0]);
        Assert.True(steps[0] < steps[1] && steps[1] < steps[2] && steps[2] < steps[3]);
    }

    [Fact]
    public void Colors_are_premultiplied()
    {
        var frame = new uint[376 * 640];
        foreach (var growth in new[] { 0.5f, 1 })
        {
            Art.Render(frame, growth);
            Assert.All(frame, p => Assert.True(Math.Max(p >> 16 & 255, Math.Max(p >> 8 & 255, p & 255)) <= p >> 24));
        }
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 200)]
    public void Tiny_windows_work(int width, int height) => _ = new CorruptionArt(width, height, 1.5f, 1, new System.Drawing.Rectangle(0, 0, 140, 30));
}

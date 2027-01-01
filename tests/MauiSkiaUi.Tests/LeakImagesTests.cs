using System.Text;
using MauiSkiaUi.LeakTests;
using SkiaSharp;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>The files of the leak scenarios: test runs of net10.0 and net11.0 side by side do not touch each other's.</summary>
public class LeakImagesTests
{
    /// <summary>A file at a fixed place would be written again, or found locked, by the other run.</summary>
    [Fact]
    public void FilesAreInAFolderOfTheirOwn()
    {
        var folder = Path.GetDirectoryName(LeakImages.CachedPath(SKColors.Teal))!;
        Assert.Equal(folder, Path.GetDirectoryName(LeakImages.CachedPath(SKColors.Purple)));
        Assert.Equal(folder, Path.GetDirectoryName(LeakScenarios.SharedVectorIcon.Source));
        Assert.StartsWith("skui-leak-", Path.GetFileName(folder)); // the rest of the name is random
    }

    [Fact]
    public async Task AFileAskedForByManyAtOnceIsWrittenOnceAndWholeForEach()
    {
        var content = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("leak image ", 10_000)));
        var written = 0;
        using var start = new ManualResetEventSlim();
        var readers = Enumerable.Range(0, 8).Select(_ => Task.Factory.StartNew(() =>
        {
            start.Wait();
            return File.ReadAllBytes(LeakImages.TempFile("many-at-once.txt", () =>
            {
                Interlocked.Increment(ref written);
                return content;
            }));
        }, TaskCreationOptions.LongRunning)).ToArray();
        start.Set();
        foreach (var read in await Task.WhenAll(readers))
            Assert.Equal(content, read);
        Assert.Equal(1, written);
    }
}

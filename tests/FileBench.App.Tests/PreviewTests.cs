using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FileBench.App.Services;
using FileBench.Core.Files;

namespace FileBench.App.Tests;

public sealed class PreviewTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("FileBench-preview-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private async Task<PreviewContent> Preview(int width, int height)
    {
        var path = Path.Combine(_folder, $"{width}x{height}.png");

        // One bit per pixel keeps even the oversized picture small to generate.
        var bitmap = BitmapSource.Create(
            width, height, 96, 96, PixelFormats.BlackWhite, null, new byte[(width + 7) / 8 * height], (width + 7) / 8);
        using (var stream = File.Create(path))
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            encoder.Save(stream);
        }

        var probe = new FakeProbe();
        var snapshot = new FileSnapshot(path, null, new FileInfo(path).Length, DateTime.UtcNow, null);
        probe.Files[path] = snapshot;
        return await new PreviewService(probe).LoadAsync(
            new FileRecord(Guid.NewGuid(), snapshot, FileDisposition.Inbox, false, DateTime.UtcNow));
    }

    [Theory]
    [InlineData(200, 20000, 13, 1280)]
    [InlineData(20000, 200, 1280, 13)]
    [InlineData(800, 600, 800, 600)]
    public async Task The_longer_side_is_limited_and_the_original_size_is_reported(
        int width, int height, int shownWidth, int shownHeight)
    {
        var preview = await Preview(width, height);

        var image = Assert.IsAssignableFrom<BitmapSource>(preview.Image);
        Assert.InRange(image.PixelWidth, shownWidth - 1, shownWidth + 1);
        Assert.InRange(image.PixelHeight, shownHeight - 1, shownHeight + 1);
        Assert.Equal((width, height), (preview.PixelWidth, preview.PixelHeight));
    }

    [Fact]
    public async Task A_picture_above_the_pixel_limit_is_not_decoded() =>
        Assert.Same(PreviewContent.None, await Preview(5001, 5000));
}

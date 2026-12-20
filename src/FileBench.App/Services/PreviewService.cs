using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FileBench.Core.Files;

namespace FileBench.App.Services;

/// <summary>What can be shown of a file. Kept in memory only and never logged.</summary>
public sealed record PreviewContent(ImageSource? Image, int PixelWidth, int PixelHeight, string? Text)
{
    public static PreviewContent None { get; } = new(null, 0, 0, null);

    /// <summary>Too small to show anything when stretched.</summary>
    public bool IsTinyImage => Image is not null && PixelWidth < 32 && PixelHeight < 32;

    public bool HasPicture => Image is not null && !IsTinyImage;
}

public interface IPreviewProvider
{
    Task<PreviewContent> LoadAsync(FileRecord file);
}

public sealed class PreviewService(IFileProbe probe) : IPreviewProvider
{
    private const long MaxImageBytes = 50 * 1024 * 1024;
    private const int TextBytes = 4096;
    private const long MaxPixels = 25_000_000;
    private const int LongestSide = 1280;

    // Decoding holds the whole picture in memory, so only a few run at once.
    private readonly SemaphoreSlim _decoding = new(2);

    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".gif",
    };

    private static readonly HashSet<string> Texts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".json", ".csv", ".log", ".xml", ".cs", ".py", ".ps1",
    };

    public async Task<PreviewContent> LoadAsync(FileRecord file)
    {
        await _decoding.WaitAsync().ConfigureAwait(false);
        try
        {
            return await Task.Run(() => Load(file)).ConfigureAwait(false);
        }
        finally
        {
            _decoding.Release();
        }
    }

    private PreviewContent Load(FileRecord file)
    {
        var extension = Path.GetExtension(file.Path);
        var isImage = Images.Contains(extension);
        if (!isImage && !Texts.Contains(extension))
        {
            return PreviewContent.None;
        }

        // Metadata only: a cloud placeholder is not downloaded just to draw a preview.
        var state = probe.Probe(file.Path, computeHash: false);
        if (state.Status != ProbeStatus.Ok || (isImage && state.Snapshot!.Size > MaxImageBytes))
        {
            return PreviewContent.None;
        }

        try
        {
            // Read only, and never stands in the way of another program saving or renaming.
            using var stream = new FileStream(
                file.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return isImage ? Picture(stream) : Text(stream);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException
            or FileFormatException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            return PreviewContent.None;
        }
    }

    private static PreviewContent Picture(Stream stream)
    {
        var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        var (width, height) = (frame.PixelWidth, frame.PixelHeight);
        if ((long)width * height > MaxPixels)
        {
            return PreviewContent.None;
        }

        stream.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        // Only the longer side is set, so the proportions are kept. The reported size stays the original.
        if (Math.Max(width, height) > LongestSide)
        {
            if (width >= height)
            {
                image.DecodePixelWidth = LongestSide;
            }
            else
            {
                image.DecodePixelHeight = LongestSide;
            }
        }

        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return new PreviewContent(image, width, height, null);
    }

    private static PreviewContent Text(Stream stream)
    {
        var buffer = new byte[TextBytes];
        var read = stream.ReadAtLeast(buffer, TextBytes, throwOnEndOfStream: false);
        return read == 0 || buffer.AsSpan(0, read).Contains((byte)0)
            ? PreviewContent.None
            : new PreviewContent(null, 0, 0, Encoding.UTF8.GetString(buffer, 0, read).TrimStart('﻿'));
    }
}

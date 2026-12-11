using Microsoft.AspNetCore.Components.Forms;

namespace ChessFixer.Client.Services;

/// <summary>A photo scaled down in the browser before it is sent: the photo itself and a small version for overviews.</summary>
public sealed record PreparedPhoto(byte[] Data, string ContentType, byte[] Thumbnail)
{
    /// <summary>Plenty for a report on a website, and a few hundred kB as JPEG.</summary>
    private const int MaxPixels = 2000;
    private const int ThumbnailPixels = 400;
    private const long MaxReadBytes = 5 * 1024 * 1024;

    /// <summary>The browser scales the chosen file down (JPEG). Throws IOException when it is no usable image, and
    /// OperationCanceledException when reading it takes too long (a phone that hangs).</summary>
    public static async Task<PreparedPhoto> FromAsync(IBrowserFile file)
    {
        var photo = await ReadAsync(await file.RequestImageFileAsync("image/jpeg", MaxPixels, MaxPixels));
        var thumbnail = await ReadAsync(await file.RequestImageFileAsync("image/jpeg", ThumbnailPixels, ThumbnailPixels));
        return new PreparedPhoto(photo, "image/jpeg", thumbnail);
    }

    private static async Task<byte[]> ReadAsync(IBrowserFile file)
    {
        await using var stream = file.OpenReadStream(MaxReadBytes);
        using var buffer = new MemoryStream();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        await stream.CopyToAsync(buffer, timeout.Token);
        return buffer.ToArray();
    }
}

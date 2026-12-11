using ChessFixer.Server.Services.Analysis;
using ChessFixer.Server.Services.Auth;
using ChessFixer.Server.Services.Games;
using ChessFixer.Shared.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace ChessFixer.Server.Controllers;

/// <summary>The photos taken at a game and the notes about it (on the computer; the phone uses GamePhoneController).</summary>
[ApiController]
[Route("api/games/{gameId:int}")]
public class GameMediaController(GameMediaService media) : ControllerBase
{
    /// <summary>The photo and its small version, plus a margin for the form.</summary>
    public const long MaxPhotoRequestBytes = ScoresheetService.MaxImageBytes + GameMediaService.MaxThumbnailBytes + 16 * 1024;

    [HttpGet("media")]
    public Task<GameMediaDto> Get(int gameId) => media.GetAsync(gameId);

    /// <summary>A photo (form: 'photo', the image, max 5 MB; 'thumbnail', a small JPEG version).</summary>
    [HttpPost("photos")]
    [RequestSizeLimit(MaxPhotoRequestBytes)]
    public async Task<GamePhotoDto> AddPhoto(int gameId, IFormFile photo, IFormFile thumbnail) =>
        await media.AddPhotoAsync(gameId, await ReadAsync(photo), photo.ContentType, await ReadAsync(thumbnail), User);

    [HttpGet("photos/{photoId:int}")]
    [NoActivityLog]
    public async Task<IActionResult> GetPhoto(int gameId, int photoId, bool thumbnail = false)
    {
        if (await media.GetImageAsync(gameId, photoId, thumbnail) is not { } image) return NotFound();
        // A photo never changes (a new photo gets a new id), so the browser may keep it.
        Response.Headers.CacheControl = "private, max-age=31536000, immutable";
        return File(image.Data, image.ContentType);
    }

    [HttpDelete("photos/{photoId:int}")]
    public async Task<IActionResult> DeletePhoto(int gameId, int photoId)
    {
        await media.DeletePhotoAsync(gameId, photoId);
        return NoContent();
    }

    [HttpPost("notes")]
    public Task<GameNoteDto> AddNote(int gameId, AddGameNoteRequest request) => media.AddNoteAsync(gameId, request, User);

    [HttpDelete("notes/{noteId:int}")]
    public async Task<IActionResult> DeleteNote(int gameId, int noteId)
    {
        await media.DeleteNoteAsync(gameId, noteId);
        return NoContent();
    }

    internal static async Task<byte[]> ReadAsync(IFormFile file)
    {
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer);
        return buffer.ToArray();
    }
}

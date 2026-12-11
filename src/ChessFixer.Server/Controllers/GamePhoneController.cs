using ChessFixer.Server.Services.Analysis;
using ChessFixer.Server.Services.Auth;
using ChessFixer.Server.Services.Games;
using ChessFixer.Shared.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ChessFixer.Server.Controllers;

/// <summary>
/// The phone page behind the QR code on a game card: no login, the game's random token is the key. On the phone
/// anyone at the game can add photos and notes, and start the analysis from a photo of the scoresheet. Removing
/// photos and notes is only possible on the computer.
/// </summary>
[ApiController]
[Route("api/game-link/{token}")]
[AllowAnonymous]
[EnableRateLimiting(ScoresheetUploadController.RateLimitPolicy)]
public class GamePhoneController(GameMediaService media, GameAnalysisService analyses) : ControllerBase
{
    /// <summary>The moves with the analysis, read-only (polled on the phone while the analysis runs).</summary>
    [HttpGet("analysis")]
    [NoActivityLog]
    public async Task<GameAnalysisDto> Analysis(string token) => await analyses.GetAsync(await media.GameIdViaPhoneAsync(token));

    [HttpGet]
    [NoActivityLog]
    public Task<GamePhoneDto> Get(string token) => media.GetPhoneAsync(token);

    /// <summary>A photo (form: 'photo', the image, max 5 MB; 'thumbnail', a small JPEG version).</summary>
    [HttpPost("photos")]
    [RequestSizeLimit(GameMediaController.MaxPhotoRequestBytes)]
    public async Task<GamePhotoDto> AddPhoto(string token, IFormFile photo, IFormFile thumbnail) =>
        await media.AddPhotoViaPhoneAsync(token, await GameMediaController.ReadAsync(photo), photo.ContentType,
            await GameMediaController.ReadAsync(thumbnail));

    [HttpGet("photos/{photoId:int}")]
    [NoActivityLog]
    public async Task<IActionResult> GetPhoto(string token, int photoId, bool thumbnail = false)
    {
        if (await media.GetImageViaPhoneAsync(token, photoId, thumbnail) is not { } image) return NotFound();
        Response.Headers.CacheControl = "private, max-age=86400";
        return File(image.Data, image.ContentType);
    }

    [HttpPost("notes")]
    public Task<GameNoteDto> AddNote(string token, AddGameNoteRequest request) => media.AddNoteViaPhoneAsync(token, request);

    /// <summary>Saves the moves replayed on the board or pasted as PGN (the analysis starts).</summary>
    [HttpPost("moves")]
    public async Task<IActionResult> SaveMoves(string token, ScoresheetPgnRequest request)
    {
        await media.SaveMovesViaPhoneAsync(token, request);
        return NoContent();
    }

    /// <summary>Starts the analysis from a photo: a link for the scoresheet wizard on the phone (page foto/{token}).</summary>
    [HttpPost("scoresheet-link")]
    public Task<ScoresheetLinkDto> CreateScoresheetLink(string token) => media.CreateScoresheetLinkViaPhoneAsync(token, User);
}

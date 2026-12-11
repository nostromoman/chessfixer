using System.Security.Claims;
using ChessFixer.Server.Data;
using ChessFixer.Server.Errors;
using ChessFixer.Server.Hubs;
using ChessFixer.Server.Services.Analysis;
using ChessFixer.Server.Services.Auth;
using ChessFixer.Shared.Dtos;
using ChessFixer.Shared.Enums;
using ChessFixer.Shared.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace ChessFixer.Server.Services.Games;

/// <summary>
/// The photos and notes of a game, added on the computer (logged in) or with a phone via the QR code on the game card
/// (no login: the game's <see cref="Game.PhoneToken"/> is the key). The phone can also start the analysis from there:
/// it gets a scoresheet link (<see cref="ScoresheetService"/>) and continues on the phone page of that link.
/// </summary>
public class GameMediaService(
    ChessFixerDbContext db,
    ScoresheetService scoresheets,
    TournamentService tournaments,
    IHubContext<TournamentHub> hub)
{
    /// <summary>The small version of a photo is sent by the browser too (about 400 px); generous for a PNG.</summary>
    public const int MaxThumbnailBytes = 1024 * 1024;

    /// <summary>How long after closing the tournament the QR code of a game card still works (for late photos).</summary>
    public static readonly TimeSpan PhoneLinkAfterClosing = TimeSpan.FromDays(14);

    // ----- On the computer (logged in) -----

    public async Task<GameMediaDto> GetAsync(int gameId)
    {
        if (!await db.Games.AnyAsync(g => g.Id == gameId)) throw new ApiException(ApiErrorCode.GameNotFound);
        return await MediaAsync(gameId);
    }

    public async Task<GamePhotoDto> AddPhotoAsync(int gameId, byte[] image, string? contentType, byte[] thumbnail,
        ClaimsPrincipal user)
    {
        var game = await db.Games.Include(g => g.Round).SingleOrDefaultAsync(g => g.Id == gameId)
                   ?? throw new ApiException(ApiErrorCode.GameNotFound);
        return await StorePhotoAsync(game, image, contentType, thumbnail, await UserNameAsync(user), viaPhone: false);
    }

    public async Task<GameNoteDto> AddNoteAsync(int gameId, AddGameNoteRequest request, ClaimsPrincipal user)
    {
        var game = await db.Games.Include(g => g.Round).SingleOrDefaultAsync(g => g.Id == gameId)
                   ?? throw new ApiException(ApiErrorCode.GameNotFound);
        return await StoreNoteAsync(game, request.Text, await UserNameAsync(user), viaPhone: false);
    }

    /// <summary>The image of a photo, or its small version; null when it does not exist (or belongs to another game).</summary>
    public async Task<(byte[] Data, string ContentType)?> GetImageAsync(int gameId, int photoId, bool thumbnail)
    {
        var photo = await db.GamePhotos.AsNoTracking()
            .Where(p => p.Id == photoId && p.GameId == gameId)
            .Select(p => new { Data = thumbnail ? p.Thumbnail : p.Data, ContentType = thumbnail ? "image/jpeg" : p.ContentType })
            .SingleOrDefaultAsync();
        return photo is null ? null : (photo.Data, photo.ContentType);
    }

    public async Task DeletePhotoAsync(int gameId, int photoId)
    {
        var photo = await db.GamePhotos.Include(p => p.Game).ThenInclude(g => g.Round)
                        .SingleOrDefaultAsync(p => p.Id == photoId && p.GameId == gameId)
                    ?? throw new ApiException(ApiErrorCode.GameMediaNotFound);
        db.GamePhotos.Remove(photo);
        await db.SaveChangesAsync();
        await NotifyAsync(photo.Game.Round.TournamentId);
    }

    public async Task DeleteNoteAsync(int gameId, int noteId)
    {
        var note = await db.GameNotes.Include(n => n.Game).ThenInclude(g => g.Round)
                       .SingleOrDefaultAsync(n => n.Id == noteId && n.GameId == gameId)
                   ?? throw new ApiException(ApiErrorCode.GameMediaNotFound);
        db.GameNotes.Remove(note);
        await db.SaveChangesAsync();
        await NotifyAsync(note.Game.Round.TournamentId);
    }

    // ----- On the phone, via the QR code on the game card (no login) -----

    /// <summary>The game of a QR code: a game with two players in a started round, of a tournament that is open or
    /// was closed less than <see cref="PhoneLinkAfterClosing"/> ago; otherwise GameLinkInvalid.</summary>
    private async Task<Game> PhoneGameAsync(string token)
    {
        var game = await db.Games
                       .Include(g => g.Round).ThenInclude(r => r.Tournament)
                       .Include(g => g.White).ThenInclude(p => p.Player)
                       .Include(g => g.Black!).ThenInclude(p => p.Player)
                       .SingleOrDefaultAsync(g => g.PhoneToken == token)
                   ?? throw new ApiException(ApiErrorCode.GameLinkInvalid);
        var closedAt = game.Round.Tournament.ClosedAt;
        if (game.Black is null || game.Round.StartedAt is null
            || (closedAt is not null && closedAt.Value + PhoneLinkAfterClosing < DateTime.UtcNow))
            throw new ApiException(ApiErrorCode.GameLinkInvalid);
        return game;
    }

    /// <summary>The game of a usable QR code; otherwise GameLinkInvalid.</summary>
    public async Task<int> GameIdViaPhoneAsync(string token) => (await PhoneGameAsync(token)).Id;

    public async Task<GamePhoneDto> GetPhoneAsync(string token)
    {
        var game = await PhoneGameAsync(token);
        var media = await MediaAsync(game.Id);
        return new GamePhoneDto(
            game.Id,
            game.White.Player.Name,
            game.Black!.Player.Name,
            game.Round.Tournament.Title,
            game.Round.Number,
            game.Board,
            game.Result,
            CanAnalyse: game.Pgn is null && game.Result is GameResult.WhiteWins or GameResult.Draw or GameResult.BlackWins,
            HasPgn: game.Pgn is not null,
            media.Photos,
            media.Notes);
    }

    public async Task<GamePhotoDto> AddPhotoViaPhoneAsync(string token, byte[] image, string? contentType, byte[] thumbnail)
    {
        var game = await PhoneGameAsync(token);
        return await StorePhotoAsync(game, image, contentType, thumbnail, null, viaPhone: true);
    }

    /// <summary>The phone saves the moves it replayed on the board or pasted as PGN; the analysis starts.</summary>
    public async Task SaveMovesViaPhoneAsync(string token, ScoresheetPgnRequest request)
    {
        var game = await PhoneGameAsync(token);
        if (game.Pgn is not null) throw new ApiException(ApiErrorCode.GameHasMoves);
        var pgn = await scoresheets.BuildPgnAsync(game.Id, request with { FromPhoto = false });
        await tournaments.SetPgnAsync(game.Round.TournamentId, game.Id, pgn.Pgn);
    }

    public async Task<GameNoteDto> AddNoteViaPhoneAsync(string token, AddGameNoteRequest request)
    {
        var game = await PhoneGameAsync(token);
        return await StoreNoteAsync(game, request.Text, null, viaPhone: true);
    }

    public async Task<(byte[] Data, string ContentType)?> GetImageViaPhoneAsync(string token, int photoId, bool thumbnail)
    {
        var game = await PhoneGameAsync(token);
        return await GetImageAsync(game.Id, photoId, thumbnail);
    }

    /// <summary>The phone starts the analysis: a scoresheet link, whose phone page does the rest.</summary>
    public async Task<ScoresheetLinkDto> CreateScoresheetLinkViaPhoneAsync(string token, ClaimsPrincipal user)
    {
        var game = await PhoneGameAsync(token);
        return await scoresheets.CreateLinkAsync(game.Id, user);
    }

    // ----- Shared -----

    private async Task<GameMediaDto> MediaAsync(int gameId)
    {
        var photos = await db.GamePhotos
            .Where(p => p.GameId == gameId)
            .OrderBy(p => p.Id)
            .Select(p => new GamePhotoDto(p.Id, p.GameId, p.UploadedAt, p.UploadedBy, p.ViaPhone))
            .ToListAsync();
        var notes = await db.GameNotes
            .Where(n => n.GameId == gameId)
            .OrderBy(n => n.Id)
            .Select(n => new GameNoteDto(n.Id, n.GameId, n.Text, n.CreatedAt, n.Author, n.ViaPhone))
            .ToListAsync();
        return new GameMediaDto(photos, notes);
    }

    private async Task<GamePhotoDto> StorePhotoAsync(Game game, byte[] image, string? contentType, byte[] thumbnail,
        string? by, bool viaPhone)
    {
        var mediaType = ScoresheetService.ValidImageType(image, contentType);
        if (thumbnail.Length == 0 || thumbnail.Length > MaxThumbnailBytes) throw new ApiException(ApiErrorCode.InvalidScoresheetImage);
        var photo = new GamePhoto
        {
            GameId = game.Id,
            Data = image,
            ContentType = mediaType,
            Thumbnail = thumbnail,
            UploadedAt = DateTime.UtcNow,
            UploadedBy = by,
            ViaPhone = viaPhone
        };
        db.GamePhotos.Add(photo);
        await db.SaveChangesAsync();
        await NotifyAsync(game.Round.TournamentId);
        return new GamePhotoDto(photo.Id, photo.GameId, photo.UploadedAt, photo.UploadedBy, photo.ViaPhone);
    }

    private async Task<GameNoteDto> StoreNoteAsync(Game game, string? text, string? author, bool viaPhone)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > GameNoteRules.MaxLength) throw new ApiException(ApiErrorCode.InvalidNote);
        var note = new GameNote
        {
            GameId = game.Id,
            Text = text,
            CreatedAt = DateTime.UtcNow,
            Author = author,
            ViaPhone = viaPhone
        };
        db.GameNotes.Add(note);
        await db.SaveChangesAsync();
        await NotifyAsync(game.Round.TournamentId);
        return new GameNoteDto(note.Id, note.GameId, note.Text, note.CreatedAt, note.Author, note.ViaPhone);
    }

    private async Task<string?> UserNameAsync(ClaimsPrincipal user) =>
        UserSession.GetUserId(user) is { } id
            ? await db.Users.Where(u => u.Id == id).Select(u => u.DisplayName).SingleOrDefaultAsync()
            : null;

    /// <summary>The game cards show how many photos and notes there are: let the open pages reload.</summary>
    private async Task NotifyAsync(int tournamentId) =>
        await hub.Clients.All.SendAsync(TournamentHubContract.TournamentChanged, tournamentId);
}

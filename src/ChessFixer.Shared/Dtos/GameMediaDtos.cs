using ChessFixer.Shared.Enums;

namespace ChessFixer.Shared.Dtos;

/// <summary>The rules for the notes of a game (checked on both sides).</summary>
public static class GameNoteRules
{
    public const int MaxLength = 2000;

    /// <summary>The name of whoever adds a photo or note on a phone.</summary>
    public const int MaxAuthorLength = 100;
}

/// <summary>A photo taken at a game (without the image data: see the image URLs).</summary>
/// <param name="UploadedBy">The user, or the name typed on the phone; null when unknown.</param>
/// <param name="ViaPhone">Added with a phone via the QR code on the game card.</param>
public record GamePhotoDto(int Id, int GameId, DateTime UploadedAt, string? UploadedBy, bool ViaPhone);

/// <summary>A note about a game.</summary>
public record GameNoteDto(int Id, int GameId, string Text, DateTime CreatedAt, string? Author, bool ViaPhone);

/// <summary>The photos and notes of a game, oldest first.</summary>
public record GameMediaDto(List<GamePhotoDto> Photos, List<GameNoteDto> Notes);

/// <param name="Author">Only used on the phone (no login): the name typed there; optional.</param>
public record AddGameNoteRequest(string Text, string? Author = null);

/// <summary>
/// The phone page behind the QR code on a game card: the game, what can be done with it, and its photos and notes.
/// </summary>
/// <param name="CanAnalyse">The game was played over the board (won, lost or drawn) and has no moves yet: the moves
/// can be added from a photo of the scoresheet.</param>
/// <param name="HasPgn">The moves were already added (the analysis is there).</param>
public record GamePhoneDto(
    int GameId,
    string White,
    string Black,
    string Tournament,
    int Round,
    int? Board,
    GameResult Result,
    bool CanAnalyse,
    bool HasPgn,
    List<GamePhotoDto> Photos,
    List<GameNoteDto> Notes);

using ChessFixer.Server.Data;
using ChessFixer.Server.Errors;
using ChessFixer.Server.Hubs;
using ChessFixer.Shared.Dtos;
using ChessFixer.Shared.Enums;
using ChessFixer.Shared.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace ChessFixer.Server.Services.Reports;

/// <summary>
/// Sends a report to the club's WordPress site as a draft blog post: the text in paragraphs, with the photos taken at
/// the games (on the computer or with a phone) uploaded to the media library: the first as featured image, the rest
/// between the paragraphs and in a gallery. The draft is finished and published in WordPress. Uses the REST API that
/// is built into WordPress, with an application password: no plugin needed.
/// </summary>
public class WordPressService(
    ChessFixerDbContext db,
    IWordPressClient client,
    Analysis.GameAnalysisService analyses,
    IHubContext<TournamentHub> hub,
    TimeProvider time,
    ILogger<WordPressService> logger)
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(20);

    // ----- Settings -----

    public async Task<WordPressSettingsDto> GetSettingsAsync() => ToDto(await LoadAsync());

    public async Task<WordPressSettingsDto> UpdateSettingsAsync(UpdateWordPressSettings request)
    {
        var settings = await LoadAsync();
        Apply(settings, request);
        await db.SaveChangesAsync();
        return ToDto(settings);
    }

    /// <summary>Tries the given settings (not saved): logs in to WordPress.</summary>
    public async Task<WordPressTestResult> TestAsync(UpdateWordPressSettings request)
    {
        var settings = await LoadAsync();
        Apply(settings, request);
        db.ChangeTracker.Clear(); // only test, never save these values
        if (!IsConfigured(settings)) return new WordPressTestResult(false, null, "Vul het adres, de gebruikersnaam en het applicatiewachtwoord in.");
        try
        {
            using var timeout = new CancellationTokenSource(TestTimeout);
            return new WordPressTestResult(true, await client.GetUserAsync(settings, timeout.Token), null);
        }
        catch (WordPressException e)
        {
            return new WordPressTestResult(false, null, e.Message);
        }
        catch (OperationCanceledException)
        {
            return new WordPressTestResult(false, null, $"Geen antwoord binnen {TestTimeout.TotalSeconds:0} seconden.");
        }
    }

    private static void Apply(AppSettings settings, UpdateWordPressSettings request)
    {
        var url = request.Url?.Trim().TrimEnd('/') ?? "";
        if (url.Length > 0 && !(Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http"))
            throw new ApiException(ApiErrorCode.InvalidSettings, "Het adres van de website moet beginnen met https://.");
        settings.WordPressUrl = url;
        settings.WordPressUserName = request.UserName?.Trim() ?? "";
        // Spaces are part of how WordPress shows an application password; it accepts it with or without them.
        if (request.Password is not null) settings.WordPressAppPassword = request.Password.Trim();
    }

    private static bool IsConfigured(AppSettings s) =>
        s.WordPressUrl.Length > 0 && s.WordPressUserName.Length > 0 && s.WordPressAppPassword.Length > 0;

    private static WordPressSettingsDto ToDto(AppSettings s) =>
        new(s.WordPressUrl, s.WordPressUserName, s.WordPressAppPassword.Length > 0);

    private async Task<AppSettings> LoadAsync()
    {
        var settings = await db.AppSettings.SingleOrDefaultAsync(s => s.Id == AppSettings.SingletonId);
        if (settings is not null) return settings;
        settings = new AppSettings();
        db.AppSettings.Add(settings);
        return settings;
    }

    // ----- A report as a draft blog post -----

    /// <summary>The report of the tournament, or with <paramref name="roundNumber"/> of that round.</summary>
    public async Task<WordPressPostDto> SendReportAsync(int tournamentId, int? roundNumber, CancellationToken cancellationToken = default)
    {
        var settings = await LoadAsync();
        if (!IsConfigured(settings)) throw new ApiException(ApiErrorCode.WordPressNotConfigured);

        var tournament = await db.Tournaments.AsNoTracking().Where(t => t.Id == tournamentId).Select(t => new { t.Title })
                             .SingleOrDefaultAsync(cancellationToken)
                         ?? throw new ApiException(ApiErrorCode.TournamentNotFound);
        AiReport? report = roundNumber is { } number
            ? await db.RoundReports.SingleOrDefaultAsync(r => r.Round.TournamentId == tournamentId && r.Round.Number == number, cancellationToken)
            : await db.TournamentReports.SingleOrDefaultAsync(r => r.TournamentId == tournamentId, cancellationToken);
        if (report?.Text is not { Length: > 0 } text) throw new ApiException(ApiErrorCode.ReportNotAvailable);

        var photos = await db.GamePhotos.AsNoTracking()
            .Where(p => p.Game.Round.TournamentId == tournamentId && (roundNumber == null || p.Game.Round.Number == roundNumber))
            .OrderBy(p => p.Game.Round.Number).ThenBy(p => p.Game.Board).ThenBy(p => p.Id)
            .Select(p => new
            {
                p.Id,
                p.Data,
                p.ContentType,
                Round = p.Game.Round.Number,
                White = p.Game.White.Player.Name,
                Black = p.Game.Black != null ? p.Game.Black.Player.Name : null
            })
            .ToListAsync(cancellationToken);

        // The games with moves, as boards for the RPB Chessboard plugin, in the order they were played.
        var gameIds = await db.Games.AsNoTracking()
            .Where(g => g.Round.TournamentId == tournamentId && g.Pgn != null
                        && (roundNumber == null || g.Round.Number == roundNumber))
            .OrderBy(g => g.Round.Number).ThenBy(g => g.Board).ThenBy(g => g.Number)
            .Select(g => g.Id)
            .ToListAsync(cancellationToken);
        var games = new List<BlogGame>();
        foreach (var gameId in gameIds) games.Add(WordPressPostBuilder.Game(await analyses.GetAsync(gameId)));

        var fallbackTitle = roundNumber is { } n ? $"{tournament.Title} – ronde {n}" : tournament.Title;
        var (title, paragraphs) = WordPressPostBuilder.Split(text, fallbackTitle);

        try
        {
            var uploaded = new List<BlogPhoto>();
            foreach (var photo in photos)
            {
                var caption = photo.Black is null ? $"{photo.White} (ronde {photo.Round})" : $"{photo.White} – {photo.Black} (ronde {photo.Round})";
                var extension = photo.ContentType switch { "image/png" => "png", "image/gif" => "gif", "image/webp" => "webp", _ => "jpg" };
                var media = await client.UploadMediaAsync(settings, photo.Data, photo.ContentType,
                    $"schaakpartij-ronde-{photo.Round}-{photo.Id}.{extension}", caption, caption, cancellationToken);
                uploaded.Add(new BlogPhoto(media.Id, media.Url, caption, photo.White, photo.Black));
            }

            var post = await client.CreateDraftAsync(settings, title, WordPressPostBuilder.Content(paragraphs, uploaded, games),
                uploaded.FirstOrDefault()?.MediaId, cancellationToken);

            report.WordPressPostId = post.Id;
            report.WordPressEditUrl = WordPressClient.EditUrl(settings, post.Id);
            report.WordPressSentAt = time.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(cancellationToken);
            await hub.Clients.All.SendAsync(TournamentHubContract.TournamentChanged, tournamentId, cancellationToken);
            logger.LogInformation("Report of tournament {TournamentId} (round {Round}) sent to WordPress as draft {PostId}.",
                tournamentId, roundNumber, post.Id);
            return new WordPressPostDto(post.Id, report.WordPressEditUrl, uploaded.Count, games.Count);
        }
        catch (WordPressException e)
        {
            logger.LogWarning(e, "WordPress refused the report of tournament {TournamentId}.", tournamentId);
            throw new ApiException(ApiErrorCode.WordPressFailed, e.Message);
        }
    }
}

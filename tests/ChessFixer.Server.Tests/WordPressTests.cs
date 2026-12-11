using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ChessFixer.Server.Data;
using ChessFixer.Server.Services.Ai;
using ChessFixer.Server.Services.Reports;
using ChessFixer.Shared.Dtos;
using ChessFixer.Shared.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ChessFixer.Server.Tests;

/// <summary>The notes of the games in the report, and the report as a draft blog post in WordPress with the photos.</summary>
public class WordPressTests : ApiTestBase
{
    private readonly FakeAi _ai = new();
    private readonly FakeWordPress _wordPress = new();

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.RemoveAll<IAiTextGenerator>();
        services.AddSingleton<IAiTextGenerator>(_ai);
        services.RemoveAll<IWordPressClient>();
        services.AddSingleton<IWordPressClient>(_wordPress);
    }

    [Fact]
    public async Task Settings_PasswordIsNeverReturned_AndKeptWhenNull()
    {
        var settings = await PutAsync<WordPressSettingsDto>("api/settings/wordpress",
            new UpdateWordPressSettings(" https://www.club.nl/ ", " redactie ", "abcd efgh ijkl"));
        Assert.Equal(new WordPressSettingsDto("https://www.club.nl", "redactie", true), settings);

        settings = await PutAsync<WordPressSettingsDto>("api/settings/wordpress", new UpdateWordPressSettings("https://www.club.nl", "redactie", null));
        Assert.True(settings.HasPassword);

        var test = await PostAsync<WordPressTestResult>("api/settings/wordpress/test", new UpdateWordPressSettings("https://www.club.nl", "redactie", null));
        Assert.True(test.Success);
        Assert.Equal("abcd efgh ijkl", _wordPress.LastSettings!.WordPressAppPassword);

        await AssertErrorAsync(await Client.PutAsJsonAsync("api/settings/wordpress", new UpdateWordPressSettings("www.club.nl", "x", null)),
            HttpStatusCode.BadRequest, ApiErrorCode.InvalidSettings);
    }

    [Fact]
    public async Task Report_UsesTheNotes_AndBecomesADraftWithThePhotos()
    {
        await PutAsync<AiSettingsDto>("api/settings/ai", new UpdateAiSettingsRequest(AiProvider.Ollama,
            new UpdateOllamaSettings("http://localhost:11434", "test-model")));
        var id = await CreateTournamentAsync();
        await AddNewPlayersAsync(id, 2);
        await StartRoundAsync(id);
        var game = Assert.Single((await GetRoundsAsync(id))[0].Games);

        // A note and two photos with a phone (no login).
        using var phone = await CreateClientAsync();
        await ReadAsync<GameNoteDto>(await phone.PostAsJsonAsync($"api/game-link/{game.PhoneToken}/notes",
            new AddGameNoteRequest("Wit had nog 3 seconden op de klok")));
        await ReadAsync<GamePhotoDto>(await phone.PostAsync($"api/game-link/{game.PhoneToken}/photos", PhotoForm()));
        await ReadAsync<GamePhotoDto>(await phone.PostAsync($"api/game-link/{game.PhoneToken}/photos", PhotoForm()));

        await FinishActiveRoundAsync(id);
        Assert.Equal(HttpStatusCode.NoContent, (await phone.PostAsJsonAsync($"api/game-link/{game.PhoneToken}/moves",
            new ScoresheetPgnRequest(["e4", "e5", "Nf3"]))).StatusCode);
        await PostAsync<TournamentDto>($"api/tournaments/{id}/close", null);

        // Not set up yet.
        await PostAsync<TournamentDto>($"api/tournaments/{id}/report", new GenerateReportRequest());
        await WaitForReportAsync(id);
        var prompt = Assert.Single(_ai.Prompts).User;
        Assert.Contains("Opmerking bij deze partij: Wit had nog 3 seconden op de klok", prompt);
        Assert.Contains("Verloop: Opening: 1. e4 e5 2. Nf3", prompt); // the course of the game, to tell its story
        Assert.DoesNotContain("Nauwkeurigheid", prompt);
        await AssertErrorAsync(await Client.PostAsync($"api/tournaments/{id}/report/wordpress", null),
            HttpStatusCode.Conflict, ApiErrorCode.WordPressNotConfigured);

        await PutAsync<WordPressSettingsDto>("api/settings/wordpress", new UpdateWordPressSettings("https://www.club.nl", "redactie", "geheim"));
        var post = await PostAsync<WordPressPostDto>($"api/tournaments/{id}/report/wordpress", null);
        Assert.Equal(2, post.Photos);
        Assert.Equal(1, post.Games);
        Assert.Equal("https://www.club.nl/wp-admin/post.php?post=500&action=edit", post.EditUrl);

        var draft = Assert.Single(_wordPress.Drafts);
        Assert.Equal("Titel", draft.Title);
        Assert.Equal(1, draft.FeaturedMediaId);                  // the first photo
        Assert.Contains("<!-- wp:paragraph -->", draft.Content);
        Assert.Contains("wp-image-2", draft.Content);             // the second photo in the text
        // The game as a board (RPB Chessboard), shown from the start; not discussed by name, so under "De partij".
        Assert.Contains("<!-- wp:shortcode -->\n[pgn navigationBoard=\"above\" navigation_board=\"above\"]\n[Event \"", draft.Content);
        Assert.Contains(">De partij</h2>", draft.Content);
        Assert.Contains("1. e4 e5 2. Nf3 1-0\n[/pgn]", draft.Content);
        Assert.Equal(2, _wordPress.Uploads.Count);
        Assert.All(_wordPress.Uploads, caption => Assert.Contains("(ronde 1)", caption));

        var report = (await GetTournamentAsync(id)).Report;
        Assert.Equal(post.EditUrl, report.WordPressEditUrl);
        Assert.NotNull(report.WordPressSentAt);
    }

    [Fact]
    public void PostBuilder_SpreadsThePhotos_AndEscapesTheText()
    {
        var (title, paragraphs) = WordPressPostBuilder.Split("Grote titel\n\nEen <b>\n\nTwee\n\nDrie\n\nVier", "Toernooi");
        Assert.Equal("Grote titel", title);
        Assert.Equal(4, paragraphs.Count);

        var photos = Enumerable.Range(1, 4).Select(i => new BlogPhoto(i, $"https://x/{i}.jpg", $"Foto {i}")).ToList();
        var content = WordPressPostBuilder.Content(paragraphs, photos);
        Assert.Contains("<p>Een &lt;b&gt;</p>", content);
        Assert.DoesNotContain("wp-image-1\"", content);           // featured image only
        Assert.True(content.IndexOf("wp-image-2", StringComparison.Ordinal) < content.IndexOf("<p>Drie</p>", StringComparison.Ordinal));
        Assert.Contains("<!-- wp:gallery", content);              // the rest at the end
        Assert.Contains("wp-image-4", content);
    }

    [Fact]
    public void PostBuilder_PutsBoardAndPhotos_UnderTheParagraphAboutTheGame()
    {
        string[] paragraphs = ["Het was druk in het clubhuis.", "De Vries won snel van Jan Bakker.", "Tot slot de stand."];
        var photos = new List<BlogPhoto>
        {
            new(1, "https://x/1.jpg", "Uitgelicht", "Piet de Vries", "Jan Bakker"),
            new(2, "https://x/2.jpg", "Bij de partij", "Piet de Vries", "Jan Bakker")
        };
        var games = new List<BlogGame> { new("Piet de Vries – Jan Bakker (ronde 1): 1-0", "1. e4 1-0", "Piet de Vries", "Jan Bakker") };

        Assert.Equal(1, WordPressPostBuilder.ParagraphAbout(paragraphs, "Piet de Vries", "Jan Bakker"));
        Assert.Equal(-1, WordPressPostBuilder.ParagraphAbout(paragraphs, "Piet de Vries", "Kees Jansen"));

        var content = WordPressPostBuilder.Content(paragraphs, photos, games);
        var about = content.IndexOf("De Vries won", StringComparison.Ordinal);
        var photo = content.IndexOf("wp-image-2", StringComparison.Ordinal);
        var board = content.IndexOf("[pgn ", StringComparison.Ordinal);
        var next = content.IndexOf("Tot slot", StringComparison.Ordinal);
        Assert.True(about < photo && photo < board && board < next);
        Assert.DoesNotContain("De partij", content); // no section at the end: the game was discussed
    }

    [Fact]
    public void PostBuilder_AnnotatesTheEngineVerdicts()
    {
        var plies = new List<PlyDto>
        {
            new(1, true, "f3", "f2f3", "fen1", Quality: MoveQuality.Inaccuracy),
            new(1, false, "e5", "e7e5", "fen2"),
            new(2, true, "g4", "g2g4", "fen3", Quality: MoveQuality.Blunder, BestSan: "e4",
                BestEvaluation: new EvaluationDto(-50, null, 40)),
            new(2, false, "Qh4#", "d8h4", "fen4")
        };
        var game = new GameAnalysisDto(1, 1, "Toernooi", 3, false, null, new GamePlayerDto(1, "Jan"), new GamePlayerDto(2, "Piet"),
            GameResult.BlackWins, "[Event \"Toernooi\"]\n[White \"Jan\"]\n[Black \"Piet\"]\n\n1. f3 e5 2. g4 Qh4# 0-1", "start",
            plies, null, new AnalysisSummaryDto(AnalysisStatus.Done, 4, 4, 12.4, 99.6), null, "Stockfish", 18, null, null);

        var blog = WordPressPostBuilder.Game(game);
        Assert.Equal("Jan – Piet (ronde 3): 0-1", blog.Title);
        Assert.Equal("[Event \"Toernooi\"]\n[White \"Jan\"]\n[Black \"Piet\"]\n\n1. f3 $6 e5 2. g4 $4 {Beter was e4 (-0,5).} 2... Qh4# 0-1", blog.Pgn);
    }

    // ---------- Helpers ----------

    private static MultipartFormDataContent PhotoForm()
    {
        byte[] photo = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];
        var form = new MultipartFormDataContent();
        foreach (var name in new[] { "photo", "thumbnail" })
        {
            var part = new ByteArrayContent(photo);
            part.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            form.Add(part, name, $"{name}.jpg");
        }
        return form;
    }

    private async Task WaitForReportAsync(int id)
    {
        for (var i = 0; i < 100; i++)
        {
            if ((await GetTournamentAsync(id)).Report.Status != ReportStatus.Generating) return;
            await Task.Delay(50);
        }
        throw new TimeoutException("The report was not written in time.");
    }

    private sealed class FakeWordPress : IWordPressClient
    {
        public record Draft(string Title, string Content, int? FeaturedMediaId);

        public AppSettings? LastSettings { get; private set; }
        public ConcurrentQueue<string> Uploads { get; } = new();
        public ConcurrentQueue<Draft> Drafts { get; } = new();

        public Task<string> GetUserAsync(AppSettings settings, CancellationToken cancellationToken)
        {
            LastSettings = settings;
            return Task.FromResult("Redactie");
        }

        public Task<WordPressMedia> UploadMediaAsync(AppSettings settings, byte[] data, string contentType, string fileName,
            string altText, string caption, CancellationToken cancellationToken)
        {
            Uploads.Enqueue(caption);
            return Task.FromResult(new WordPressMedia(Uploads.Count, $"https://www.club.nl/media/{Uploads.Count}.jpg"));
        }

        public Task<WordPressPost> CreateDraftAsync(AppSettings settings, string title, string content, int? featuredMediaId,
            CancellationToken cancellationToken)
        {
            Drafts.Enqueue(new Draft(title, content, featuredMediaId));
            return Task.FromResult(new WordPressPost(500, "https://www.club.nl/?p=500"));
        }
    }

    private sealed class FakeAi : IAiTextGenerator
    {
        public ConcurrentQueue<AiPrompt> Prompts { get; } = new();
        public AiProvider Provider => AiProvider.Ollama;
        public bool IsConfigured(AppSettings settings) => settings.OllamaModel.Length > 0;
        public string Describe(AppSettings settings) => $"Fake ({settings.OllamaModel})";

        public Task<string> GenerateAsync(AppSettings settings, AiPrompt prompt, CancellationToken cancellationToken)
        {
            Prompts.Enqueue(prompt);
            return Task.FromResult("Titel\n\nEerste alinea\n\nTweede alinea\n\nDerde alinea");
        }

        public Task<IReadOnlyList<string>> TestConnectionAsync(AppSettings settings, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>(["test-model"]);
    }
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ChessFixer.Shared.Dtos;
using ChessFixer.Shared.Enums;

namespace ChessFixer.Server.Tests;

public class GameMediaTests : ApiTestBase
{
    private static readonly byte[] Photo = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];

    private static MultipartFormDataContent PhotoForm()
    {
        var form = new MultipartFormDataContent();
        var photo = new ByteArrayContent(Photo);
        photo.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(photo, "photo", "photo.jpg");
        var thumbnail = new ByteArrayContent(Photo);
        thumbnail.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(thumbnail, "thumbnail", "thumbnail.jpg");
        return form;
    }

    [Fact]
    public async Task QrCode_OnlyForAStartedRound_AndPhoneAddsPhotosAndNotes()
    {
        var id = await CreateTournamentAsync();
        await AddNewPlayersAsync(id, 2);

        // The pending pairing has no QR code yet.
        Assert.Null(Assert.Single((await GetRoundsAsync(id))[0].Games).PhoneToken);

        await StartRoundAsync(id);
        var game = Assert.Single((await GetRoundsAsync(id))[0].Games);
        var token = Assert.IsType<string>(game.PhoneToken);

        using var phone = await CreateClientAsync(); // not logged in
        var page = await ReadAsync<GamePhoneDto>(await phone.GetAsync($"api/game-link/{token}"));
        Assert.Equal(game.Id, page.GameId);
        Assert.False(page.CanAnalyse); // no result yet
        Assert.Empty(page.Photos);

        var photo = await ReadAsync<GamePhotoDto>(await phone.PostAsync($"api/game-link/{token}/photos", PhotoForm()));
        Assert.Null(photo.UploadedBy);
        Assert.True(photo.ViaPhone);
        var note = await ReadAsync<GameNoteDto>(await phone.PostAsJsonAsync($"api/game-link/{token}/notes",
            new AddGameNoteRequest("Tijdnood op zet 30!")));
        Assert.Null(note.Author);
        await AssertErrorAsync(await phone.PostAsJsonAsync($"api/game-link/{token}/notes", new AddGameNoteRequest("  ")),
            HttpStatusCode.BadRequest, ApiErrorCode.InvalidNote);

        var image = await phone.GetAsync($"api/game-link/{token}/photos/{photo.Id}?thumbnail=true");
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);

        // The card counts them; the computer sees them and can remove them (the phone cannot).
        game = Assert.Single((await GetRoundsAsync(id))[0].Games);
        Assert.Equal((1, 1), (game.PhotoCount, game.NoteCount));
        var media = await GetAsync<GameMediaDto>($"api/games/{game.Id}/media");
        Assert.Single(media.Photos);
        Assert.Equal("Tijdnood op zet 30!", Assert.Single(media.Notes).Text);
        Assert.Equal(HttpStatusCode.NoContent, (await Client.DeleteAsync($"api/games/{game.Id}/photos/{photo.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Client.DeleteAsync($"api/games/{game.Id}/notes/{note.Id}")).StatusCode);

        // With a result the phone can start the analysis.
        await SetResultAsync(id, game.Id, GameResult.Draw);
        page = await ReadAsync<GamePhoneDto>(await phone.GetAsync($"api/game-link/{token}"));
        Assert.True(page.CanAnalyse);
        var link = await ReadAsync<ScoresheetLinkDto>(await phone.PostAsync($"api/game-link/{token}/scoresheet-link", null));
        Assert.Equal(HttpStatusCode.OK, (await phone.PostAsync($"api/scoresheet-upload/{link.Token}/open", null)).StatusCode);

        // Or replayed on the board / pasted as PGN: the moves are saved, once.
        await AssertErrorAsync(await phone.PostAsJsonAsync($"api/game-link/{token}/moves", new ScoresheetPgnRequest(["e4", "e4"])),
            HttpStatusCode.BadRequest, ApiErrorCode.InvalidPgn);
        Assert.Equal(HttpStatusCode.NoContent,
            (await phone.PostAsJsonAsync($"api/game-link/{token}/moves", new ScoresheetPgnRequest(["e4", "e5", "Nf3"]))).StatusCode);
        page = await ReadAsync<GamePhoneDto>(await phone.GetAsync($"api/game-link/{token}"));
        Assert.True(page.HasPgn);
        var analysis = await ReadAsync<GameAnalysisDto>(await phone.GetAsync($"api/game-link/{token}/analysis"));
        Assert.Equal(game.Id, analysis.GameId);
        await AssertErrorAsync(await phone.PostAsJsonAsync($"api/game-link/{token}/moves", new ScoresheetPgnRequest(["d4"])),
            HttpStatusCode.Conflict, ApiErrorCode.GameHasMoves);

        await AssertErrorAsync(await phone.GetAsync("api/game-link/unknown-token"), HttpStatusCode.NotFound, ApiErrorCode.GameLinkInvalid);
    }

    [Fact]
    public async Task Computer_AddsPhotosAndNotes_GoneWithTheTournament()
    {
        var id = await CreateTournamentAsync();
        await AddNewPlayersAsync(id, 2);
        await StartRoundAsync(id);
        var game = Assert.Single((await GetRoundsAsync(id))[0].Games);

        var photo = await ReadAsync<GamePhotoDto>(await Client.PostAsync($"api/games/{game.Id}/photos", PhotoForm()));
        Assert.Equal(LeaderDisplayName, photo.UploadedBy);
        Assert.False(photo.ViaPhone);
        var note = await PostAsync<GameNoteDto>($"api/games/{game.Id}/notes", new AddGameNoteRequest("Mooie partij"));
        Assert.Equal(LeaderDisplayName, note.Author);

        Assert.Equal(HttpStatusCode.NoContent, (await Client.DeleteAsync($"api/tournaments/{id}")).StatusCode);
        await AssertErrorAsync(await Client.GetAsync($"api/games/{game.Id}/media"), HttpStatusCode.NotFound, ApiErrorCode.GameNotFound);
    }
}

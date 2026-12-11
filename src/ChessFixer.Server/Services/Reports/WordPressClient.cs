using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;
using ChessFixer.Server.Data;

namespace ChessFixer.Server.Services.Reports;

/// <summary>An image uploaded to the WordPress media library.</summary>
public record WordPressMedia(int Id, string Url);

/// <summary>A post created in WordPress.</summary>
public record WordPressPost(int Id, string Link);

/// <summary>
/// The WordPress REST API (built into WordPress, no plugin needed), authenticated with an application password
/// (WordPress 5.6+: Users, Profile, Application passwords). Errors are thrown as <see cref="WordPressException"/>.
/// </summary>
public interface IWordPressClient
{
    /// <summary>The display name of the user the application password belongs to (to test the settings).</summary>
    Task<string> GetUserAsync(AppSettings settings, CancellationToken cancellationToken);

    Task<WordPressMedia> UploadMediaAsync(AppSettings settings, byte[] data, string contentType, string fileName,
        string altText, string caption, CancellationToken cancellationToken);

    /// <summary>Creates a draft post (status 'draft'): it is finished and published in WordPress.</summary>
    Task<WordPressPost> CreateDraftAsync(AppSettings settings, string title, string content, int? featuredMediaId,
        CancellationToken cancellationToken);
}

/// <summary>WordPress refused or did not answer; the message is Dutch, for the user.</summary>
public class WordPressException(string message, Exception? inner = null) : Exception(message, inner);

public class WordPressClient(IHttpClientFactory httpClients) : IWordPressClient
{
    public const string HttpClientName = "wordpress";

    private sealed record UserAnswer(string? Name);
    private sealed record MediaAnswer(int Id, [property: JsonPropertyName("source_url")] string? SourceUrl);
    private sealed record PostAnswer(int Id, string? Link);
    private sealed record ErrorAnswer(string? Code, string? Message);

    public async Task<string> GetUserAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        using var request = Request(settings, HttpMethod.Get, "users/me?context=edit");
        var user = await SendAsync<UserAnswer>(request, cancellationToken);
        return user.Name ?? settings.WordPressUserName;
    }

    public async Task<WordPressMedia> UploadMediaAsync(AppSettings settings, byte[] data, string contentType, string fileName,
        string altText, string caption, CancellationToken cancellationToken)
    {
        using var request = Request(settings, HttpMethod.Post, "media");
        var content = new ByteArrayContent(data);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = $"\"{fileName}\"" };
        request.Content = content;
        var media = await SendAsync<MediaAnswer>(request, cancellationToken);

        // The alternative text and caption are set afterwards (the upload itself only takes the file).
        using var update = Request(settings, HttpMethod.Post, $"media/{media.Id}");
        update.Content = JsonContent.Create(new { alt_text = altText, caption });
        await SendAsync<MediaAnswer>(update, cancellationToken);

        return new WordPressMedia(media.Id, media.SourceUrl ?? "");
    }

    public async Task<WordPressPost> CreateDraftAsync(AppSettings settings, string title, string content, int? featuredMediaId,
        CancellationToken cancellationToken)
    {
        using var request = Request(settings, HttpMethod.Post, "posts");
        request.Content = JsonContent.Create(new Dictionary<string, object>
        {
            ["title"] = title,
            ["content"] = content,
            ["status"] = "draft",
            ["featured_media"] = featuredMediaId ?? 0
        });
        var post = await SendAsync<PostAnswer>(request, cancellationToken);
        return new WordPressPost(post.Id, post.Link ?? "");
    }

    /// <summary>
    /// Like a browser, the client says who it is and that it wants JSON. Web hosts with a firewall (mod_security and
    /// the like) answer a request without a User-Agent or Accept header with 406 Not Acceptable.
    /// </summary>
    public static void Configure(HttpClient client)
    {
        // Uploading the photos of a whole tournament can take a while on a slow site.
        client.Timeout = TimeSpan.FromMinutes(2);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; ChessFixer/1.0; +https://wordpress.org/)");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        client.DefaultRequestHeaders.Accept.ParseAdd("*/*;q=0.8");
    }

    /// <summary>The address of the REST API of the site: {site}/wp-json/wp/v2/.</summary>
    public static string ApiBase(AppSettings settings) => $"{settings.WordPressUrl.TrimEnd('/')}/wp-json/wp/v2/";

    /// <summary>Where a post is edited in WordPress.</summary>
    public static string EditUrl(AppSettings settings, int postId) =>
        $"{settings.WordPressUrl.TrimEnd('/')}/wp-admin/post.php?post={postId}&action=edit";

    private static HttpRequestMessage Request(AppSettings settings, HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, ApiBase(settings) + path);
        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{settings.WordPressUserName}:{settings.WordPressAppPassword}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        return request;
    }

    private async Task<T> SendAsync<T>(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await httpClients.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException e)
        {
            throw new WordPressException($"WordPress is niet bereikbaar: {e.Message}", e);
        }
        catch (TaskCanceledException e) when (!cancellationToken.IsCancellationRequested)
        {
            throw new WordPressException("WordPress gaf niet op tijd antwoord.", e);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                ErrorAnswer? error = null;
                try { error = await response.Content.ReadFromJsonAsync<ErrorAnswer>(cancellationToken); }
                catch { /* not a WordPress error answer (e.g. no REST API at this address) */ }
                throw new WordPressException((int)response.StatusCode switch
                {
                    401 or 403 => $"WordPress weigert de inlog: controleer de gebruikersnaam en het applicatiewachtwoord, en of deze gebruiker berichten mag schrijven. {error?.Message}".Trim(),
                    404 => "Op dit adres is geen WordPress REST API gevonden. Controleer het adres van de website.",
                    406 => "De webhost blokkeert het verzoek (406 Not Acceptable), meestal door een firewall of beveiligingsregel " +
                           "(mod_security, Wordfence, Cloudflare). Vraag de webhost om verzoeken naar /wp-json/ van ChessFixer toe te staan.",
                    _ => $"WordPress gaf een fout ({(int)response.StatusCode}): {error?.Message ?? response.ReasonPhrase}"
                });
            }
            try
            {
                return await response.Content.ReadFromJsonAsync<T>(cancellationToken)
                       ?? throw new WordPressException("WordPress gaf een leeg antwoord.");
            }
            catch (System.Text.Json.JsonException e)
            {
                throw new WordPressException("Het antwoord komt niet van WordPress. Controleer het adres van de website.", e);
            }
        }
    }
}

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ChessFixer.Shared.Dtos;
using ChessFixer.Shared.Enums;

namespace ChessFixer.Server.Services.Reports;

/// <summary>A photo for the blog post, already uploaded to WordPress.</summary>
/// <param name="White">The players of the game it was taken at: the photo goes with the paragraph about that game.</param>
public record BlogPhoto(int MediaId, string Url, string Caption, string? White = null, string? Black = null);

/// <summary>A game with moves for the blog post, shown as a board by the RPB Chessboard plugin ([pgn] shortcode).</summary>
/// <param name="Title">"Jan – Piet (ronde 2): 1-0".</param>
/// <param name="Summary">The accuracy of both players, when the analysis is done; null otherwise.</param>
/// <param name="Pgn">The moves with header tags and the engine's verdicts as annotations.</param>
/// <param name="White">The players: the board goes with the paragraph about the game.</param>
public record BlogGame(string Title, string? Summary, string Pgn, string? White = null, string? Black = null);

/// <summary>
/// Turns a report (title on the first line, paragraphs separated by an empty line), the photos and the games with
/// moves into the content of a WordPress post, in Gutenberg blocks: it opens in the block editor as separate
/// paragraphs, images and boards. The first photo is the featured image; the next ones are spread between the
/// paragraphs (after every second paragraph). After the text come the games, each as a [pgn] shortcode of the RPB
/// Chessboard plugin (an interactive board with the moves), and what is left of the photos goes into a gallery at the end.
/// </summary>
public static partial class WordPressPostBuilder
{
    private static readonly CultureInfo Dutch = CultureInfo.GetCultureInfo("nl-NL");

    /// <summary>The first line is the title (as the AI is asked to write it); the rest are paragraphs.</summary>
    public static (string Title, List<string> Paragraphs) Split(string text, string fallbackTitle)
    {
        var lines = text.Replace("\r\n", "\n").Trim().Split('\n');
        var first = lines[0].Trim().Trim('#', '*', ' ');
        var hasTitle = lines.Length > 1 && first.Length is > 0 and <= 120;
        var body = string.Join('\n', hasTitle ? lines.Skip(1) : lines);
        var paragraphs = body
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        return (hasTitle ? first : fallbackTitle, paragraphs);
    }

    /// <summary>
    /// The options of the [pgn] shortcode: the board is shown above the moves from the start (not only in a pop-up when
    /// a move is clicked). Both spellings, for older (navigation_board) and newer (navigationBoard) plugin versions.
    /// </summary>
    public const string PgnShortcodeOptions = "navigationBoard=\"above\" navigation_board=\"above\"";

    /// <param name="photos">The photos; the first is the featured image (not repeated in the text).</param>
    /// <param name="games">The games with moves, each as a board ([pgn] shortcode of RPB Chessboard).</param>
    /// <remarks>
    /// A photo and a board go right after the first paragraph that names both players of their game (by full, first
    /// or last name). The photos of games that are not discussed are spread over the other paragraphs (after every
    /// second one) and the rest go into a gallery at the end; the boards of those games into "De partijen" at the end.
    /// </remarks>
    public static string Content(IReadOnlyList<string> paragraphs, IReadOnlyList<BlogPhoto> photos,
        IReadOnlyList<BlogGame>? games = null)
    {
        games ??= [];
        var photosAt = photos.Skip(1).ToLookup(p => ParagraphAbout(paragraphs, p.White, p.Black));
        var gamesAt = games.ToLookup(g => ParagraphAbout(paragraphs, g.White, g.Black));
        var spread = new Queue<BlogPhoto>(photosAt[-1]);

        var content = new StringBuilder();
        for (var i = 0; i < paragraphs.Count; i++)
        {
            content.Append(Paragraph(paragraphs[i]));
            var here = photosAt[i].ToList();
            if (here.Count == 1) content.Append(Image(here[0], nested: false));
            else if (here.Count > 1) content.Append(Gallery(here));
            foreach (var game in gamesAt[i]) content.Append(Board(game));
            // A photo of a game that is not discussed: after every second paragraph that has none, not after the last.
            if (here.Count == 0 && !gamesAt[i].Any() && i % 2 == 1 && i < paragraphs.Count - 1 && spread.Count > 0)
                content.Append(Image(spread.Dequeue(), nested: false));
        }
        var rest = gamesAt[-1].ToList();
        if (rest.Count > 0)
        {
            content.Append(Heading(rest.Count == 1 ? "De partij" : "De partijen", 2));
            foreach (var game in rest) content.Append(Board(game));
        }
        if (spread.Count > 0) content.Append(Gallery(spread));
        return content.ToString();
    }

    private static string Board(BlogGame game) =>
        Heading(game.Title, 3)
        + (game.Summary is { } summary ? Paragraph(summary) : "")
        + Shortcode($"[pgn {PgnShortcodeOptions}]\n{game.Pgn}\n[/pgn]");

    /// <summary>The first paragraph that names both players (full, first or last name); -1 when there is none.</summary>
    public static int ParagraphAbout(IReadOnlyList<string> paragraphs, string? white, string? black)
    {
        if (string.IsNullOrWhiteSpace(white) || string.IsNullOrWhiteSpace(black)) return -1;
        for (var i = 0; i < paragraphs.Count; i++)
            if (Names(paragraphs[i], white) && Names(paragraphs[i], black)) return i;
        return -1;
    }

    /// <summary>The text mentions the player: the full name, or the first or the last word of it as a whole word
    /// ("de Vries" counts as Vries; words of fewer than 3 letters are not used on their own).</summary>
    private static bool Names(string text, string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var candidates = new[] { name.Trim(), words[0], words[^1] }.Where(c => c.Length >= 3).Distinct();
        return candidates.Any(c => Regex.IsMatch(text, $@"(?<!\p{{L}}){Regex.Escape(c)}(?!\p{{L}})", RegexOptions.IgnoreCase));
    }

    private static string Paragraph(string text)
    {
        var html = string.Join("<br>", text.Split('\n').Select(line => WebUtility.HtmlEncode(line.Trim())));
        return $"<!-- wp:paragraph -->\n<p>{html}</p>\n<!-- /wp:paragraph -->\n\n";
    }

    private static string Heading(string text, int level)
    {
        var attributes = level == 2 ? "" : $" {{\"level\":{level}}}";
        return $"<!-- wp:heading{attributes} -->\n<h{level} class=\"wp-block-heading\">{WebUtility.HtmlEncode(text)}</h{level}>\n<!-- /wp:heading -->\n\n";
    }

    /// <summary>A shortcode block: WordPress passes the text to the plugin as it is.</summary>
    private static string Shortcode(string text) => $"<!-- wp:shortcode -->\n{text}\n<!-- /wp:shortcode -->\n\n";

    private static string Image(BlogPhoto photo, bool nested)
    {
        var attributes = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["id"] = photo.MediaId,
            ["sizeSlug"] = "large",
            ["linkDestination"] = "none"
        });
        var caption = WebUtility.HtmlEncode(photo.Caption);
        return $"<!-- wp:image {attributes} -->\n" +
               $"<figure class=\"wp-block-image size-large\"><img src=\"{WebUtility.HtmlEncode(photo.Url)}\" alt=\"{caption}\" " +
               $"class=\"wp-image-{photo.MediaId}\"/><figcaption class=\"wp-element-caption\">{caption}</figcaption></figure>\n" +
               "<!-- /wp:image -->\n" + (nested ? "" : "\n");
    }

    private static string Gallery(IEnumerable<BlogPhoto> photos) =>
        "<!-- wp:gallery {\"linkTo\":\"none\"} -->\n" +
        "<figure class=\"wp-block-gallery has-nested-images columns-default is-cropped\">" +
        string.Concat(photos.Select(p => Image(p, nested: true))) +
        "</figure>\n<!-- /wp:gallery -->\n";

    // ----- A game as annotated PGN for the board in the post -----

    /// <summary>
    /// The game for RPB Chessboard: the header tags of the stored PGN and the moves, with the engine's verdict per move
    /// as the usual annotation ($6 ?!, $2 ?, $4 ??) and, for a mistake or blunder, a comment with the better move.
    /// Without analysis (or when the moves could not all be read) the stored PGN as it is.
    /// </summary>
    public static BlogGame Game(GameAnalysisDto game)
    {
        var result = ResultToken(game.Result);
        var title = $"{game.White.Name} – {game.Black.Name} ({(game.IsCatchUp ? "inhaalpartij" : $"ronde {game.Round}")}): {result}";
        var pgn = game.Pgn ?? "";
        if (game.MoveError is not null || game.Plies.Count == 0)
            return new BlogGame(title, null, pgn.Trim(), game.White.Name, game.Black.Name);

        var text = new StringBuilder();
        foreach (Match header in HeaderLine().Matches(pgn)) text.Append(header.Value.Trim()).Append('\n');
        text.Append('\n');

        var moves = new StringBuilder();
        var afterComment = false;
        foreach (var ply in game.Plies)
        {
            if (ply.White) moves.Append($"{ply.MoveNumber}. ");
            else if (afterComment) moves.Append($"{ply.MoveNumber}... ");
            moves.Append(ply.San);
            afterComment = false;
            if (Nag(ply.Quality) is { } nag) moves.Append(' ').Append(nag);
            if (ply.Quality is MoveQuality.Mistake or MoveQuality.Blunder && ply.BestSan is { } best)
            {
                var evaluation = ply.BestEvaluation is { } e ? $" ({Evaluation(e)})" : "";
                moves.Append($" {{Beter was {best}{evaluation}.}}");
                afterComment = true;
            }
            moves.Append(' ');
        }
        moves.Append(result);
        text.Append(Wrap(moves.ToString()));

        var summary = game.Analysis is { Status: AnalysisStatus.Done, WhiteAccuracy: { } white, BlackAccuracy: { } black }
            ? $"Nauwkeurigheid volgens Stockfish: {game.White.Name} {white.ToString("0", Dutch)}%, {game.Black.Name} {black.ToString("0", Dutch)}%."
            : null;
        return new BlogGame(title, summary, text.ToString().Trim(), game.White.Name, game.Black.Name);
    }

    private static string? Nag(MoveQuality? quality) => quality switch
    {
        MoveQuality.Inaccuracy => "$6",
        MoveQuality.Mistake => "$2",
        MoveQuality.Blunder => "$4",
        _ => null
    };

    private static string Evaluation(EvaluationDto evaluation) => evaluation switch
    {
        { Mate: 0 } => "mat",
        { Mate: { } mate } => $"mat in {Math.Abs(mate)}",
        { Centipawns: { } cp } => (cp / 100.0).ToString("+0.0;-0.0;0.0", Dutch),
        _ => ""
    };

    private static string ResultToken(GameResult result) => result switch
    {
        GameResult.WhiteWins or GameResult.WhiteWinsByForfeit => "1-0",
        GameResult.BlackWins or GameResult.BlackWinsByForfeit => "0-1",
        GameResult.Draw => "1/2-1/2",
        _ => "*"
    };

    /// <summary>PGN lines of at most 80 characters (the standard), broken between tokens, never inside a comment.</summary>
    private static string Wrap(string movetext)
    {
        var lines = new StringBuilder();
        var line = new StringBuilder();
        foreach (var token in Tokens().Matches(movetext).Select(m => m.Value))
        {
            if (line.Length > 0 && line.Length + 1 + token.Length > 80)
            {
                lines.Append(line).Append('\n');
                line.Clear();
            }
            if (line.Length > 0) line.Append(' ');
            line.Append(token);
        }
        lines.Append(line);
        return lines.ToString();
    }

    [GeneratedRegex(@"^\s*\[[A-Za-z0-9_]+\s+""(?:[^""\\]|\\.)*""\]\s*$", RegexOptions.Multiline)]
    private static partial Regex HeaderLine();

    /// <summary>A comment {...} as one token, otherwise anything between spaces.</summary>
    [GeneratedRegex(@"\{[^}]*\}|\S+")]
    private static partial Regex Tokens();
}

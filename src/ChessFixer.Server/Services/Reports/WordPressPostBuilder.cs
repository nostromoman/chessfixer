using System.Net;
using System.Text;
using System.Text.Json;

namespace ChessFixer.Server.Services.Reports;

/// <summary>A photo for the blog post, already uploaded to WordPress.</summary>
public record BlogPhoto(int MediaId, string Url, string Caption);

/// <summary>
/// Turns a report (title on the first line, paragraphs separated by an empty line) and the photos of the games into the
/// content of a WordPress post, in Gutenberg blocks: it opens in the block editor as separate paragraphs and images.
/// The first photo is the featured image; the next ones are spread between the paragraphs (after every second
/// paragraph), and what is left goes into a gallery at the end.
/// </summary>
public static class WordPressPostBuilder
{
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

    /// <param name="photos">The photos in the order they should appear; the first is the featured image (not repeated).</param>
    public static string Content(IReadOnlyList<string> paragraphs, IReadOnlyList<BlogPhoto> photos)
    {
        var inline = new Queue<BlogPhoto>(photos.Skip(1));
        var content = new StringBuilder();
        for (var i = 0; i < paragraphs.Count; i++)
        {
            content.Append(Paragraph(paragraphs[i]));
            // A photo after every second paragraph, not after the last one.
            if (i % 2 == 1 && i < paragraphs.Count - 1 && inline.Count > 0) content.Append(Image(inline.Dequeue(), nested: false));
        }
        if (inline.Count > 0) content.Append(Gallery(inline));
        return content.ToString();
    }

    private static string Paragraph(string text)
    {
        var html = string.Join("<br>", text.Split('\n').Select(line => WebUtility.HtmlEncode(line.Trim())));
        return $"<!-- wp:paragraph -->\n<p>{html}</p>\n<!-- /wp:paragraph -->\n\n";
    }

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
}

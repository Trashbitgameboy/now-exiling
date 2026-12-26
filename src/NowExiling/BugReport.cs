using System.Text.RegularExpressions;

namespace NowExiling;

/// <summary>Bereitet aus der Nummer, die /bug in die Zwischenablage legt, einen Forumbeitrag vor.</summary>
public static partial class BugReport
{
    // Mit oder ohne Text davor, Ziffern auch in Dreiergruppen: "Bug Report ID: #1841885510", "3,697,625,389".
    [GeneratedRegex(@"^\s*(?:[^\d\r\n]{0,60}[:#\s])?#?(?<id>\d{5,10}|\d{1,3}(?:[.,\s]\d{3}){1,3})\.?\s*$")]
    private static partial Regex Id();

    public static string? ParseId(string text)
    {
        var m = Id().Match(text);
        return m.Success ? string.Concat(m.Groups["id"].Value.Where(char.IsAsciiDigit)) : null;
    }

    /// <summary>
    /// Adresse des leeren Beitrags. Die Daten stehen hinter dem #, gehen also nicht an den Server;
    /// browser/poe-bug-post.user.js trägt sie ein.
    /// </summary>
    public static string ForumUrl(bool isPoe2, string id, string systemInfo, IEnumerable<string> images, int failedUploads)
    {
        // PoE 2 meldet seit dem 14.12.2026 auf der eigenen Website, das alte Forum 2214 ist gesperrt.
        var forum = isPoe2
            ? "https://pathofexile2.com/community/feedback"
            : "https://www.pathofexile.com/forum/new-thread/413";
        var url = forum
            + $"#bugid={id}&sys={Uri.EscapeDataString(systemInfo)}";
        foreach (var image in images) url += $"&img={Uri.EscapeDataString(image)}";
        return failedUploads > 0 ? $"{url}&failed={failedUploads}" : url;
    }
}

namespace NowExiling;

/// <summary>Von Hand hinterlegte Charakter-Links. Das Programm fragt poe.ninja nicht selbst ab.</summary>
public static class PoeNinja
{
    /// <summary>Nimmt nur https-Adressen von poe.ninja an, die Discord als Button akzeptiert.</summary>
    public static string? ParseLink(string text) =>
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out var url)
        && url.Scheme == Uri.UriSchemeHttps
        && url.Host is "poe.ninja" or "www.poe.ninja"
        && url.AbsolutePath != "/"
        // Discord erlaubt höchstens 512 Zeichen.
        && url.AbsoluteUri.Length <= 512
            ? url.AbsoluteUri
            : null;
}

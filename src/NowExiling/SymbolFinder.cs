namespace NowExiling;

/// <summary>Bild als 0xRRGGBB je Bildpunkt.</summary>
public record PixelImage(int Width, int Height, int[] Pixels);

/// <summary>Ein gelerntes Kartensymbol: quadratischer Ausschnitt (R, G, B je Bildpunkt), verglichen wird nur der Kreis darin.</summary>
public record Symbol(MarkKind Kind, int Radius, byte[] Rgb);

/// <summary>Findet auf einem Bild alle Stellen, die wie ein angeklicktes Symbol aussehen.</summary>
public static class SymbolFinder
{
    /// <summary>Mehr gleiche Symbole hat keine Expedition; dann wurde Hintergrund angeklickt.</summary>
    public const int MaxMatches = 60;

    // Die Karte ist halb durchsichtig, darum darf ein Teil der Bildpunkte abweichen.
    private const double RequiredShare = 0.7;
    private const int ColorTolerance = 45;

    /// <summary>Sucht alle gelernten Symbole.</summary>
    public static List<Mark> FindAll(PixelImage image, IEnumerable<Symbol> symbols)
    {
        var marks = new List<Mark>();
        foreach (var symbol in symbols)
        {
            // Den Zünder gibt es nur einmal; der beste Treffer steht vorn.
            var most = symbol.Kind == MarkKind.Detonator ? 1 : MaxMatches;
            foreach (var at in (Find(image, symbol) ?? []).Take(most))
                Place(marks, new(symbol.Kind, at), symbol.Radius);
        }
        return marks;
    }

    /// <summary>Setzt eine Markierung und ersetzt, was an dieser Stelle schon steht.</summary>
    public static void Place(List<Mark> marks, Mark mark, int radius)
    {
        marks.RemoveAll(m => Gap(m.At, mark.At) <= radius
            || mark.Kind == MarkKind.Detonator && m.Kind == MarkKind.Detonator);
        marks.Add(mark);
    }

    public static double Gap(MapPoint a, MapPoint b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    public static Symbol? Cut(PixelImage image, MarkKind kind, int x, int y, int radius)
    {
        if (x < radius || y < radius || x + radius >= image.Width || y + radius >= image.Height) return null;
        var size = 2 * radius + 1;
        var rgb = new byte[size * size * 3];
        for (var i = 0; i < size * size; i++)
        {
            var pixel = image.Pixels[(y - radius + i / size) * image.Width + x - radius + i % size];
            (rgb[3 * i], rgb[3 * i + 1], rgb[3 * i + 2]) = ((byte)(pixel >> 16), (byte)(pixel >> 8), (byte)pixel);
        }
        return new(kind, radius, rgb);
    }

    /// <summary>Liefert die Mitten der Treffer oder null, wenn das Symbol zu wenig eindeutig ist.</summary>
    public static List<MapPoint>? Find(PixelImage image, Symbol symbol)
    {
        var (r, size) = (symbol.Radius, 2 * symbol.Radius + 1);
        var circle = (from dy in Enumerable.Range(-r, size)
                      from dx in Enumerable.Range(-r, size)
                      where dx * dx + dy * dy <= r * r
                      // Verstreute Reihenfolge, damit falsche Stellen nach wenigen Vergleichen ausscheiden.
                      orderby (dx * 73 + dy * 179 & 0xFF), dy, dx
                      let i = 3 * ((dy + r) * size + dx + r)
                      select (Offset: dy * image.Width + dx,
                          Color: symbol.Rgb[i] << 16 | symbol.Rgb[i + 1] << 8 | symbol.Rgb[i + 2])).ToArray();
        var allowed = (int)(circle.Length * (1 - RequiredShare));
        var limit = MaxMatches * size * size;

        var hits = new List<(int X, int Y, int Misses)>();
        Parallel.For(r, Math.Max(r, image.Height - r), (y, loop) =>
        {
            for (var x = r; x < image.Width - r; x++)
            {
                var (center, misses) = (y * image.Width + x, 0);
                foreach (var (offset, color) in circle)
                    if (!Similar(image.Pixels[center + offset], color) && ++misses > allowed) break;
                if (misses > allowed) continue;
                lock (hits)
                {
                    hits.Add((x, y, misses));
                    if (hits.Count > limit) loop.Stop();
                }
            }
        });
        if (hits.Count > limit) return null;

        var found = new List<MapPoint>();
        foreach (var (x, y, _) in hits.OrderBy(h => h.Misses).ThenBy(h => h.Y).ThenBy(h => h.X))
        {
            if (found.Any(f => Gap(f, new(x, y)) <= r)) continue;
            found.Add(new(x, y));
            if (found.Count > MaxMatches) return null;
        }
        return found;
    }

    private static bool Similar(int a, int b) =>
        Math.Abs((a >> 16 & 0xFF) - (b >> 16 & 0xFF)) <= ColorTolerance &&
        Math.Abs((a >> 8 & 0xFF) - (b >> 8 & 0xFF)) <= ColorTolerance &&
        Math.Abs((a & 0xFF) - (b & 0xFF)) <= ColorTolerance;
}

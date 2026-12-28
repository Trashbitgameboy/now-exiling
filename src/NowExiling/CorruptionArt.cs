using System.Drawing;

namespace NowExiling;

/// <summary>
/// Berechnet das Gewucher, das von den Rändern in ein Fenster wächst: ein Höhenbild aus Haut und Ranken, danach beleuchtet.
/// Selbst gezeichnet, ohne Bilder aus dem Spiel. Texte und Knöpfe bleiben frei, die Ranken wachsen um sie herum.
/// </summary>
public sealed class CorruptionArt
{
    /// <summary>Anteil des Wachstums, in dem ein einzelner Punkt erscheint.</summary>
    private const float Fade = 0.07f;

    public int Width { get; }
    public int Height { get; }
    /// <summary>Farben des fertigen Bildes, mit Alpha multipliziert (0xAARRGGBB).</summary>
    private readonly uint[] _pixels;
    /// <summary>Wann der Punkt beim Wachsen erscheint, von 0 bis 1.</summary>
    private readonly float[] _birth;
    private readonly float[] _height;
    /// <summary>0 auf Texten und Knöpfen, 1 mit genug Abstand dazu.</summary>
    private readonly float[] _room;
    private readonly float _scale;
    private readonly int _seed;

    /// <param name="scale">1 bei 96 dpi.</param>
    /// <param name="spared">Texte und Knöpfe, die ganz frei bleiben.</param>
    public CorruptionArt(int width, int height, float scale, int seed, params Rectangle[] spared)
    {
        (Width, Height, _scale, _seed) = (width, height, scale, seed);
        _pixels = new uint[width * height];
        _birth = new float[width * height];
        _height = new float[width * height];
        _room = new float[width * height];
        Array.Fill(_birth, 1);
        Array.Fill(_room, 1);
        foreach (var area in spared) Spare(area);
        GrowSkin();
        GrowTendrils();
        Shade();
        // Die letzte Spitze erscheint genau am Ende.
        var last = 0.01f;
        for (var i = 0; i < _birth.Length; i++) if (_height[i] > 0) last = Math.Max(last, _birth[i]);
        for (var i = 0; i < _birth.Length; i++) _birth[i] = Math.Min(1, _birth[i] / last);
    }

    /// <summary>Schreibt das Bild zum Stand <paramref name="growth"/> (0 leer, 1 ausgewachsen).</summary>
    public void Render(Span<uint> target, float growth)
    {
        if (growth >= 1) { _pixels.CopyTo(target); return; }
        var front = growth * (1 + Fade);
        for (var i = 0; i < _pixels.Length; i++)
        {
            var visible = _pixels[i] == 0 ? 0 : Math.Clamp((front - _birth[i]) / Fade, 0, 1);
            target[i] = visible switch { 0 => 0, 1 => _pixels[i], _ => Scale(_pixels[i], visible) };
        }
    }

    public byte Alpha(int x, int y) => (byte)(_pixels[y * Width + x] >> 24);

    private static uint Scale(uint color, float by)
    {
        var f = (uint)(by * 256);
        return ((color >> 8 & 0xFF00FF) * f & 0xFF00FF00) | ((color & 0xFF00FF) * f >> 8 & 0xFF00FF);
    }

    private void Spare(Rectangle area)
    {
        float margin = 2 * _scale, fade = 9 * _scale;
        var reach = (int)(margin + fade) + 1;
        for (var y = Math.Max(0, area.Top - reach); y < Math.Min(Height, area.Bottom + reach); y++)
            for (var x = Math.Max(0, area.Left - reach); x < Math.Min(Width, area.Right + reach); x++)
            {
                float dx = Math.Max(0, Math.Max(area.Left - x, x - area.Right + 1)), dy = Math.Max(0, Math.Max(area.Top - y, y - area.Bottom + 1));
                var room = Math.Clamp((MathF.Sqrt(dx * dx + dy * dy) - margin) / fade, 0, 1);
                _room[y * Width + x] = Math.Min(_room[y * Width + x], room);
            }
    }

    private float RoomAt(float x, float y) => _room[Math.Clamp((int)y, 0, Height - 1) * Width + Math.Clamp((int)x, 0, Width - 1)];

    /// <summary>Dünne, löchrige Haut direkt am Rand.</summary>
    private void GrowSkin()
    {
        var reach = Math.Min(17 * _scale, Math.Min(Width, Height) * 0.06f);
        Parallel.For(0, Height, y =>
        {
            for (var x = 0; x < Width; x++)
            {
                float edge = Math.Min(Math.Min(x, Width - 1 - x), Math.Min(y, Height - 1 - y));
                if (edge > reach * 1.8f) continue;
                float u = x / _scale, v = y / _scale;
                var limit = reach * (0.15f + 1.6f * Noise(u / 46, v / 46, 1)) * _room[y * Width + x];
                if (edge >= limit) continue;
                // Falten: Grate dort, wo das Rauschen durch die Mitte geht.
                var fold = 1 - Math.Abs(2 * Noise(u / 11 + 2 * Noise(u / 23, v / 23, 2), v / 11, 3) - 1);
                var i = y * Width + x;
                _height[i] = _scale * (0.6f + 3.2f * fold * fold) * MathF.Sqrt(1 - edge / limit);
                _birth[i] = 0.3f * edge / reach;
            }
        });
    }

    private void GrowTendrils()
    {
        var random = new Random(_seed);
        float around = 2 * (Width + Height), size = Math.Min(Width, Height);
        for (var at = 0f; at < around; at += _scale * (12 + 24 * random.NextSingle()))
        {
            // Jede Ranke bekommt eigenen Zufall, damit sich beim Blättern nicht alle ändern, wenn eine vor einem Text endet.
            var own = new Random(random.Next());
            var (x, y, angle) = at < Width ? (at, 0f, 90f)
                : at < Width + Height ? (Width, at - Width, 180f)
                : at < 2 * Width + Height ? (at - Width - Height, Height, 270f)
                : (0f, at - 2 * Width - Height, 0f);
            // Viele kurze, wenige lange Ranken; lange sind auch dicker.
            var reach = MathF.Pow(random.NextSingle(), 2.6f);
            var length = Math.Min(size * (0.07f + 0.42f * reach), _scale * (26 + 340 * reach));
            var radius = _scale * (1.1f + 3.4f * reach + 0.9f * random.NextSingle());
            Tendril(own, x, y, (angle + 100 * (random.NextSingle() - 0.5f)) * MathF.PI / 180, radius, length, 0.15f * random.NextSingle(), 0);
        }
    }

    /// <summary>Zieht eine Ranke, die sich windet, verzweigt, dünner wird und sich am Ende einrollt.</summary>
    private void Tendril(Random random, float x, float y, float angle, float radius, float length, float birth, int depth)
    {
        var step = Math.Max(0.6f, _scale * 0.8f);
        float phase = random.NextSingle() * 100, curl = (random.Next(2) * 2 - 1) * (0.5f + random.NextSingle()), duration = length / (_scale * 450);
        for (var done = 0f; done < length; done += step)
        {
            var part = done / length;
            var bend = 0.062f * (Noise(phase + done / (_scale * 26), depth, 4) - 0.5f) * 2;
            // Zum Ende hin immer enger.
            bend += curl * 0.1f * MathF.Pow(part, 7);
            var room = RoomAt(x, y);
            if (room < 1)
            {
                // Von Texten und Knöpfen wegdrehen.
                float across = RoomAt(x + 2 * _scale, y) - RoomAt(x - 2 * _scale, y), down = RoomAt(x, y + 2 * _scale) - RoomAt(x, y - 2 * _scale);
                bend += 0.45f * (MathF.Cos(angle) * down - MathF.Sin(angle) * across);
            }
            angle += bend * step / _scale;
            x += MathF.Cos(angle) * step;
            y += MathF.Sin(angle) * step;
            room = RoomAt(x, y);
            if (room <= 0) return;
            // Knoten machen die Ranke unregelmäßig dick.
            var thick = radius * MathF.Pow(1 - part, 0.65f) * (0.78f + 0.5f * Noise(phase + done / (_scale * 7), 9, 5)) * (0.3f + 0.7f * room);
            var time = Math.Min(birth + duration * part, 1);
            Stamp(x, y, thick, time);
            if (depth < 3 && radius > _scale * 1.2f && random.NextSingle() < 0.021f * step / _scale)
                Tendril(random, x, y, angle + (random.Next(2) * 2 - 1) * (0.5f + 0.6f * random.NextSingle()),
                    thick * 0.62f, (length - done) * (0.35f + 0.4f * random.NextSingle()), time, depth + 1);
        }
    }

    private void Stamp(float cx, float cy, float radius, float time)
    {
        radius = Math.Max(radius, 0.45f * _scale);
        int left = Math.Max(0, (int)(cx - radius)), right = Math.Min(Width - 1, (int)(cx + radius) + 1);
        int top = Math.Max(0, (int)(cy - radius)), bottom = Math.Min(Height - 1, (int)(cy + radius) + 1);
        for (var y = top; y <= bottom; y++)
            for (var x = left; x <= right; x++)
            {
                float dx = x - cx, dy = y - cy, inside = radius * radius - dx * dx - dy * dy;
                if (inside <= 0) continue;
                var i = y * Width + x;
                var height = MathF.Sqrt(inside) + 0.8f * _scale;
                if (height <= _height[i]) continue;
                if (_height[i] == 0 || time < _birth[i]) _birth[i] = time;
                _height[i] = height;
            }
    }

    private void Shade()
    {
        var radius = Math.Max(2, (int)(5 * _scale));
        var shadow = Blur(_height, radius);
        // Der Schatten erscheint mit den Ranken daneben.
        var shadowBirth = Blur([.. _height.Zip(_birth, (h, b) => h * b)], radius);
        var corner = 8 * _scale; // Fenster haben unter Windows 11 unten runde Ecken.
        Parallel.For(0, Height, y =>
        {
            for (var x = 0; x < Width; x++)
            {
                var i = y * Width + x;
                var h = _height[i];
                var dark = Math.Min(0.4f, shadow[i] / (3.2f * _scale));
                if (h == 0 && dark < 0.01f) continue;

                if (h == 0) _birth[i] = Math.Min(1, shadowBirth[i] / shadow[i]);
                var dx = (At(x + 1, y) - At(x - 1, y)) / 2;
                var dy = (At(x, y + 1) - At(x, y - 1)) / 2;
                var n = 1 / MathF.Sqrt(dx * dx + dy * dy + 1);
                // Licht von links oben, dazu ein nasser Glanz.
                var light = Math.Max(0, (0.5f * dx + 0.62f * dy + 0.6f) * n);
                var shine = MathF.Pow(Math.Max(0, (0.36f * dx + 0.45f * dy + 0.82f) * n), 26);
                var tone = Noise(x / _scale / 34, y / _scale / 34, 6);
                var cover = Math.Clamp(h / _scale, 0, 1) * 0.88f;

                var red = 15 + (52 + 88 * tone) * light + 105 * shine;
                var green = 2 + 12 * tone * light + 58 * shine;
                var blue = 5 + 17 * light + 56 * shine;
                var alpha = cover + (1 - cover) * dark;
                var keep = Math.Min(1, 2 * _room[i]);
                float cx = Math.Max(0, Math.Max(corner - x, x - (Width - 1 - corner))), cy = Math.Max(0, y - (Height - 1 - corner));
                if (cx > 0 && cy > 0) keep *= Math.Clamp(corner - MathF.Sqrt(cx * cx + cy * cy) + 0.5f, 0, 1);
                // Nach innen durchscheinend, damit Text darunter lesbar bleibt.
                var inward = Math.Min(Math.Min(x, Width - 1 - x), Math.Min(y, Height - 1 - y)) / (_scale * 80);
                keep *= 1 - 0.45f * Math.Min(1, inward);
                // Der Schatten ist fast schwarzes Rot.
                var under = (1 - cover) * dark;
                _pixels[i] = (uint)(255 * alpha * keep) << 24 | Channel((red * cover + 16 * under) * keep) << 16
                    | Channel((green * cover) * keep) << 8 | Channel((blue * cover + 2 * under) * keep);
                // Vormultiplizierte Farben dürfen nie heller als Alpha sein.
                uint Channel(float value) => (uint)Math.Clamp(value, 0, 255 * alpha * keep);
            }
        });
    }

    private float At(int x, int y) => _height[Math.Clamp(y, 0, Height - 1) * Width + Math.Clamp(x, 0, Width - 1)];

    /// <summary>Zweimal gemittelt, erst waagerecht, dann senkrecht.</summary>
    private float[] Blur(float[] source, int radius)
    {
        var across = new float[source.Length];
        var result = new float[source.Length];
        Parallel.For(0, Height, y => Average(source, across, y * Width, 1, Width, radius));
        Parallel.For(0, Width, x => Average(across, result, x, Width, Height, radius));
        return result;
    }

    private static void Average(float[] from, float[] to, int start, int stride, int count, int radius)
    {
        var sum = 0f;
        for (var i = -radius; i < count; i++)
        {
            if (i + radius < count) sum += from[start + (i + radius) * stride];
            if (i - radius - 1 >= 0) sum -= from[start + (i - radius - 1) * stride];
            if (i >= 0) to[start + i * stride] = Math.Max(0, sum) / (2 * radius + 1);
        }
    }

    /// <summary>Weiches Rauschen von 0 bis 1.</summary>
    private float Noise(float x, float y, int layer)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float fx = x - ix, fy = y - iy;
        fx *= fx * (3 - 2 * fx);
        fy *= fy * (3 - 2 * fy);
        float top = Lattice(ix, iy) + (Lattice(ix + 1, iy) - Lattice(ix, iy)) * fx;
        float bottom = Lattice(ix, iy + 1) + (Lattice(ix + 1, iy + 1) - Lattice(ix, iy + 1)) * fx;
        return top + (bottom - top) * fy;

        float Lattice(int a, int b)
        {
            var h = (uint)(a * 374761393 + b * 668265263 + (_seed * 31 + layer) * 1274126177);
            h = (h ^ h >> 13) * 1274126177;
            return (h ^ h >> 16) / (float)uint.MaxValue;
        }
    }
}

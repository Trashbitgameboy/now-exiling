namespace NowExiling;

/// <summary>Werte für den Routenplaner, je Spiel getrennt.</summary>
public class ExpeditionSettings
{
    public int Charges { get; set; } = 5;
    // Anteile der Bildhöhe, damit sie nach einem Wechsel der Auflösung noch passen.
    // Startwerte sind geschätzt und müssen einmal im Spiel abgeglichen werden.
    public double Reach { get; set; } = 0.105;
    public double Blast { get; set; } = 0.028;
    /// <summary>Angeklickte Symbole; sie werden auf dem nächsten Bild von selbst gesucht.</summary>
    public List<Symbol> Symbols { get; set; } = [];
}

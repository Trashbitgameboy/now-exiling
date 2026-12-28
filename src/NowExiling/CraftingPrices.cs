using System.Globalization;
using System.Net;
using System.Text.Json;

namespace NowExiling;

/// <summary>Währung, in der die Einkaufsliste rechnet.</summary>
public enum PriceUnit { ExaltedAndChaos, Exalted, Chaos, Divine }

/// <summary>Eine Zeile der Einkaufsliste. Price ist der Preis je Stück in Exalted Orbs, null wenn unbekannt.</summary>
public record ShoppingLine(string Name, int Count, double? Price, bool UpTo = false);

/// <summary>Durchschnittspreise einer Liga in Exalted Orbs.</summary>
public record LeaguePrices(string League, IReadOnlyDictionary<string, double> InExalted);

/// <summary>
/// Preise aus den offenen Handelsdaten von Grinding Gear Games: je Stunde eine Datei mit allen Tauschgeschäften der Währungsbörse.
/// Die laufende Stunde gibt es noch nicht.
/// </summary>
public static class CraftingPrices
{
    private const string Url = "https://web.poecdn.com/api/currency-exchange/poe2/";

    /// <summary>So viele Stunden zusammen, damit auch selten Gehandeltes einen Preis hat.</summary>
    private const int Hours = 2;

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("now-exiling");
        return client;
    }

    /// <summary>Beginn der laufenden Stunde. Bis dahin reichen die neuesten Preise.</summary>
    public static DateTimeOffset CurrentHour(DateTimeOffset now) => DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds() / 3600 * 3600);

    /// <summary>Ligen nach Zahl der Märkte, die größte zuerst.</summary>
    public static async Task<List<LeaguePrices>> Fetch(DateTimeOffset hour, IReadOnlyDictionary<string, string> currency)
    {
        var files = new List<byte[]>();
        for (var i = 1; i <= Hours; i++)
            files.Add(await Http.GetByteArrayAsync($"{Url}{hour.AddHours(-i).ToUnixTimeSeconds()}"));
        return await Task.Run(() => Read(files, currency));
    }

    /// <param name="currency">Namen und interne Namen der Währungen, für die Preise gebraucht werden.</param>
    public static List<LeaguePrices> Read(IEnumerable<byte[]> files, IReadOnlyDictionary<string, string> currency)
    {
        string exalted = currency["Exalted Orb"], divine = currency["Divine Orb"], chaos = currency["Chaos Orb"];
        // Je Liga: gezahlte Menge und erhaltene Menge für jedes Paar aus Ware und Zahlungsmittel.
        var leagues = new Dictionary<string, (HashSet<string> Markets, Dictionary<(string Item, string Money), (double Paid, double Got)> Trades)>();
        foreach (var file in files)
        {
            using var json = JsonDocument.Parse(file);
            foreach (var market in json.RootElement.GetProperty("markets").EnumerateArray())
            {
                var pair = market.GetProperty("market_pair").EnumerateArray().Select(p => p.GetString()!).ToList();
                if (pair.Count != 2) continue;
                var league = market.GetProperty("league").GetString()!;
                if (!leagues.TryGetValue(league, out var entry)) leagues[league] = entry = ([], []);
                entry.Markets.Add(market.GetProperty("market_id").GetString()!);
                var volume = market.GetProperty("volume_traded");
                foreach (var (item, money) in new[] { (pair[0], pair[1]), (pair[1], pair[0]) })
                {
                    if (money != exalted && money != divine && money != chaos) continue;
                    var sum = entry.Trades.GetValueOrDefault((item, money));
                    entry.Trades[(item, money)] = (sum.Paid + volume.GetProperty(money).GetDouble(), sum.Got + volume.GetProperty(item).GetDouble());
                }
            }
        }

        var result = new List<LeaguePrices>();
        foreach (var (league, (_, trades)) in leagues.OrderByDescending(l => l.Value.Markets.Count))
        {
            double Rate(string money) => money == exalted ? 1
                : trades.GetValueOrDefault((money, exalted)) is { Got: > 0 } t ? t.Paid / t.Got : 0;
            var prices = new Dictionary<string, double> { ["Exalted Orb"] = 1 };
            foreach (var (name, id) in currency)
            {
                if (id == exalted) continue;
                double paid = 0, got = 0;
                foreach (var money in new[] { exalted, divine, chaos })
                {
                    if (Rate(money) is not (> 0 and var rate)) continue;
                    var trade = trades.GetValueOrDefault((id, money));
                    (paid, got) = (paid + trade.Paid * rate, got + trade.Got);
                }
                if (paid > 0 && got > 0) prices[name] = paid / got;
            }
            if (prices.Count > 1) result.Add(new(league, prices));
        }
        return result;
    }

    /// <summary>Alles, was die Schritte einmal verbrauchen. Optionale Schritte zählen nicht mit.</summary>
    public static List<ShoppingLine> List(IEnumerable<CraftStep> steps, LeaguePrices? prices, IReadOnlyDictionary<string, string> currency)
    {
        var counts = new Dictionary<string, int>();
        void Add(string name, int count)
        {
            if (currency.ContainsKey(name)) counts[name] = counts.GetValueOrDefault(name) + count;
        }
        foreach (var step in steps.Where(s => !s.Optional))
        {
            if (step.Catalyst != step.Currency) Add(step.Currency, 1);
            foreach (var omen in step.Omens) Add(omen, 1);
            if (step.Catalyst is not null) Add(step.Catalyst, CatalystsForFullQuality);
        }
        return [.. counts.Select(c => new ShoppingLine(c.Key, c.Value,
            prices?.InExalted.TryGetValue(c.Key, out var price) == true ? price : null, c.Key.EndsWith("Catalyst")))];
    }

    /// <summary>Höchstzahl für 20 % Qualität. Je nach Item gibt einer mehr als 1 %, die genauen Werte sind nicht belegt.</summary>
    private const int CatalystsForFullQuality = 20;

    /// <summary>Preis in der gewählten Währung. Hat die Börse dafür keinen Kurs, steht er in Exalted Orbs da.</summary>
    public static string Format(double exalted, LeaguePrices prices, PriceUnit unit)
    {
        var chaos = prices.InExalted.GetValueOrDefault("Chaos Orb");
        var divine = prices.InExalted.GetValueOrDefault("Divine Orb");
        return unit switch
        {
            PriceUnit.Divine when divine > 0 => $"{Amount(exalted / divine, 2)} div",
            PriceUnit.Chaos when chaos > 0 => $"{Amount(exalted / chaos)} chaos",
            PriceUnit.ExaltedAndChaos when chaos > 0 => $"{Amount(exalted)} ex / {Amount(exalted / chaos)} chaos",
            _ => $"{Amount(exalted)} ex",
        };
    }

    /// <param name="digits">Nachkommastellen für Werte unter 10.</param>
    private static string Amount(double value, int digits = 1)
    {
        var german = CultureInfo.GetCultureInfo("de-DE");
        var smallest = Math.Pow(10, -digits);
        return value > 0 && value < smallest ? $"<{smallest.ToString(german)}" : value.ToString(value < 10 ? "0." + new string('#', digits) : "N0", german);
    }
}

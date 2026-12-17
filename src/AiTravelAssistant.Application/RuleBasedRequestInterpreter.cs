using System.Globalization;
using System.Text.RegularExpressions;

namespace AiTravelAssistant.Application;

/// <summary>
/// A conservative Russian/English MVP parser. Unknown values stay unknown instead
/// of being silently replaced with plausible-looking defaults.
/// </summary>
public sealed class RuleBasedRequestInterpreter : IRequestInterpreter
{
    private static readonly RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    public TravelRequirements Interpret(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var normalized = Regex.Replace(text.Trim(), @"\s+", " ");
        var missing = new List<string>();

        var destination = ParseDestination(normalized);
        if (destination is null) missing.Add("destination");

        var travelers = ParseTravelers(normalized);
        if (travelers is null) missing.Add("travelers");

        var nights = ParseInt(normalized, @"(?<!\d)(\d+)\s*(?:ноч(?:ей|и|ь)|nights?)\b");
        if (nights is null) missing.Add("nights");

        var budget = ParseBudget(normalized);
        if (budget is null) missing.Add("budget");

        var category = ParseInt(normalized, @"(?:отел\w*\s*)?(\d+)\s*(?:\*|звезд\w*|stars?)\b");
        if (category is null) missing.Add("hotelCategory");

        var mealPlan = ParseMealPlan(normalized);
        if (mealPlan is null) missing.Add("mealPlan");

        var (from, to) = ParseDeparturePeriod(normalized);
        if (from is null) missing.Add("departurePeriod");

        return new TravelRequirements(destination, travelers, nights, from, to, budget, category, mealPlan, missing);
    }

    private static string? ParseDestination(string text)
    {
        if (Regex.IsMatch(text, @"\bтурц\w*|\bturkey\b", Options)) return "Turkey";
        var match = Regex.Match(text, @"\bdestination\s*:?\s*([\p{L}-]+)", Options);
        if (!match.Success) return null;
        var value = match.Groups[1].Value;
        return value.Equals("turkey", StringComparison.OrdinalIgnoreCase) ? "Turkey" : value;
    }

    private static int? ParseTravelers(string text)
    {
        var match = Regex.Match(text,
            @"семь[яи]\s+из\s+(тр[её]х|двух|четыр[её]х|пяти|\d+)|family\s+of\s+(\d+)|(?:для|на)\s+(\d+)\s*(?:человек|турист\w*)|(\d+)\s*(?:человек|турист\w*|people|persons?)\b", Options);
        if (!match.Success) return null;
        var raw = match.Groups.Cast<Group>().Skip(1).FirstOrDefault(g => g.Success)?.Value;
        if (raw is null) return null;
        return raw.ToLowerInvariant() switch
        {
            "трех" or "трёх" => 3,
            "двух" => 2,
            "четырех" or "четырёх" => 4,
            "пяти" => 5,
            _ => int.TryParse(raw, out var value) && value > 0 ? value : null
        };
    }

    private static int? ParseInt(string text, string pattern)
    {
        var match = Regex.Match(text, pattern, Options);
        return match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : null;
    }

    private static decimal? ParseBudget(string text)
    {
        var match = Regex.Match(text,
            @"(?:бюджет\s*(?:до|:)?|до|budget\s*(?:up\s*to|:)?|up\s*to)\s*([\d][\d\s.,]*)\s*(?:₽|руб\w*|rub(?:les?)?)?", Options);
        if (!match.Success) return null;
        var digits = Regex.Replace(match.Groups[1].Value, @"[\s.]", "").Replace(',', '.');
        return decimal.TryParse(digits, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) && value > 0 ? value : null;
    }

    private static string? ParseMealPlan(string text)
    {
        if (Regex.IsMatch(text, @"all[\s-]?inclusive|\bAI\b|всё\s+включено|все\s+включено", Options)) return "AI";
        if (Regex.IsMatch(text, @"\bRO\b|без\s+питан\w*|только\s+проживан\w*", Options)) return "RO";
        if (Regex.IsMatch(text, @"\bBB\b|завтрак\w*|bed\s+and\s+breakfast", Options)) return "BB";
        if (Regex.IsMatch(text, @"\bHB\b|полупансион", Options)) return "HB";
        if (Regex.IsMatch(text, @"\bFB\b|полный\s+пансион", Options)) return "FB";
        return null;
    }

    private static (DateOnly? From, DateOnly? To) ParseDeparturePeriod(string text)
    {
        var month = 0;
        var months = new (string Pattern, int Month)[]
        {
            (@"январ\w*", 1), (@"феврал\w*", 2), (@"март\w*", 3), (@"апрел\w*", 4),
            (@"ма[йя]\b", 5), (@"июн\w*", 6), (@"июл\w*", 7), (@"август\w*", 8),
            (@"сентябр\w*", 9), (@"октябр\w*", 10), (@"ноябр\w*", 11), (@"декабр\w*", 12),
            (@"\bjanuary\b", 1), (@"\bfebruary\b", 2), (@"\bmarch\b", 3), (@"\bapril\b", 4),
            (@"\bmay\b", 5), (@"\bjune\b", 6), (@"\bjuly\b", 7), (@"\baugust\b", 8),
            (@"\bseptember\b", 9), (@"\boctober\b", 10), (@"\bnovember\b", 11), (@"\bdecember\b", 12)
        };
        foreach (var item in months)
            if (Regex.IsMatch(text, item.Pattern, Options)) { month = item.Month; break; }
        if (month == 0) return (null, null);

        var today = DateOnly.FromDateTime(DateTime.Today);
        var yearMatch = Regex.Match(text, @"\b(20\d{2})\b", Options);
        var year = yearMatch.Success ? int.Parse(yearMatch.Groups[1].Value, CultureInfo.InvariantCulture) : today.Year;
        if (!yearMatch.Success && new DateOnly(year, month, 1) < today) year++;
        var from = new DateOnly(year, month, 1);
        return (from, from.AddMonths(1).AddDays(-1));
    }
}

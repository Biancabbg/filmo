using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Filmo;

/// <summary>Regras de classificação a partir do nome e da categoria (listas IPTV raramente informam).</summary>
public static partial class Classifier
{
    public static readonly int[] Ratings = { 0, 10, 12, 14, 16, 18 };

    [GeneratedRegex(@"\b(adult|adults|adulto|adultos|xxx|porn|porno|erotic|erotico|eroticos|sexy hot|playboy)\b|\+\s?18|\b18\s?\+")]
    private static partial Regex Adult();
    [GeneratedRegex(@"[\[\(]\s?(10|12|14|16|18)\s?(anos)?\s?[\]\)]|\b(10|12|14|16|18) anos\b")]
    private static partial Regex Marker();
    [GeneratedRegex(@"\b(infantil|infantis|kids|desenho|desenhos|cartoon|cartoons|crianca|criancas|gloob|gloobinho|nick jr|disney junior|discovery kids)\b")]
    private static partial Regex Kids();
    [GeneratedRegex(@"[\(\[](19\d\d|20\d\d)[\)\]]|\s-\s(19\d\d|20\d\d)\s*$")]
    private static partial Regex YearRx();

    public static string Fold(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    public static void Apply(MediaItem item, bool forceAdult = false)
    {
        var text = Fold(item.Category + " | " + item.Name);
        if (forceAdult || Adult().IsMatch(text)) { item.Rating = 18; item.IsKids = false; }
        else
        {
            var m = Marker().Match(text);
            item.Rating = m.Success ? int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[3].Value) : 0;
            item.IsKids = item.Rating == 0 && Kids().IsMatch(text);
        }
        if (item.Year == null)
        {
            var y = YearRx().Match(item.Name);
            if (y.Success) item.Year = int.Parse(y.Groups[1].Success ? y.Groups[1].Value : y.Groups[2].Value);
        }
    }

    public static bool Allowed(MediaItem item, int limit) =>
        limit >= 18 || (limit <= 0 ? item.IsKids : item.Rating <= limit);

    public static int AgeOn(DateTime birth, DateTime today)
    {
        var age = today.Year - birth.Year;
        if (birth.Date > today.Date.AddYears(-age)) age--;
        return age;
    }

    /// <summary>Limite da sessão: o menor entre o perfil e a idade informada.</summary>
    public static int EffectiveLimit(int profileMax, int age) =>
        Math.Min(profileMax, Ratings.Where(r => r <= age).DefaultIfEmpty(0).Max());

    public static string Label(int rating) => rating <= 0 ? "L" : rating.ToString();
}

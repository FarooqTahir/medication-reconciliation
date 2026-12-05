using System.Globalization;
using System.Text.RegularExpressions;

namespace MedRec.Api.Reconciliation;

public sealed record ParsedProduct(string Ingredient, decimal? StrengthMg, string? Form, bool ExtendedRelease);

/// <summary>
/// Reads ingredient, strength and form from a medication name. Works on RxNorm-style names
/// ("Losartan Potassium 50 MG Oral Tablet") and on patient-entered text ("lisinopril 20mg tablet").
/// Fully deterministic: the same text always gives the same result.
/// </summary>
public static partial class DrugText
{
    private static readonly HashSet<string> SaltWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "hydrochloride", "hcl", "sodium", "potassium", "calcium", "magnesium", "besylate", "maleate",
        "succinate", "tartrate", "mesylate", "citrate", "sulfate", "acetate", "phosphate",
    };

    [GeneratedRegex(@"(?<value>\d+(?:\.\d+)?)\s*(?<unit>mg|mcg|µg|g)\b", RegexOptions.IgnoreCase)]
    private static partial Regex StrengthPattern();

    [GeneratedRegex(@"\b(?:\d+\s*hr|er|xr|xl|sr|extended release|extended-release)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ExtendedReleasePattern();

    public static ParsedProduct Parse(string name)
    {
        var text = name.Trim();
        var strength = StrengthPattern().Match(text);
        var beforeStrength = strength.Success ? text[..strength.Index] : text;

        var ingredientWords = Regex.Split(beforeStrength, @"\s+")
            .Select(w => w.Trim().ToLowerInvariant())
            .Where(w => w.Length > 0 && !SaltWords.Contains(w) && !Regex.IsMatch(w, @"^\d+$") && w is not "hr")
            .ToList();

        decimal? mg = null;
        if (strength.Success)
        {
            var value = decimal.Parse(strength.Groups["value"].Value, CultureInfo.InvariantCulture);
            mg = strength.Groups["unit"].Value.ToLowerInvariant() switch
            {
                "g" => value * 1000,
                "mcg" or "µg" => value / 1000,
                _ => value,
            };
        }

        var form = strength.Success ? text[(strength.Index + strength.Length)..].Trim() : null;
        return new ParsedProduct(
            string.Join(' ', ingredientWords),
            mg,
            string.IsNullOrWhiteSpace(form) ? null : form,
            ExtendedReleasePattern().IsMatch(text));
    }
}

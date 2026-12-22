using System;
using System.Text.RegularExpressions;

namespace WellWise;

/// <summary>
///     Helpers for the game's label markup. GameHelper exposes raw label strings such as
///     "[Cold] damage to [Attack|Attacks]"; the displayed text is "Cold damage to Attacks".
/// </summary>
public static class LabelText
{
    private static readonly Regex MarkupTokenRegex = new(@"\[(?<first>[^\]|]+)(?:\|(?<second>[^\]]+))?\]", RegexOptions.Compiled);

    public static string StripMarkup(string value)
    {
        if (string.IsNullOrEmpty(value) || !value.Contains('['))
            return value;

        return MarkupTokenRegex.Replace(value, match =>
        {
            var display = match.Groups["second"];
            if (display.Success && !string.IsNullOrWhiteSpace(display.Value))
                return display.Value;

            return match.Groups["first"].Value;
        });
    }
}

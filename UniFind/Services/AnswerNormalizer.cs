using System.Text.RegularExpressions;

namespace UniFind.Services;

public static class AnswerNormalizer
{
    public static string Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return "";
        var s = input.Trim().ToLowerInvariant();
        s = Regex.Replace(s, @"[\u064B-\u0652\u0640]", "");
        s = s.Replace('أ', 'ا').Replace('إ', 'ا').Replace('آ', 'ا')
             .Replace('ى', 'ي').Replace('ة', 'ه');
        return Regex.Replace(s, @"\s+", " ");
    }
}

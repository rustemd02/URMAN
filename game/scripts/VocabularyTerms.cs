namespace Urman.Godot;

/// <summary>Recognise a printed form while retaining its dictionary headword.</summary>
internal static class VocabularyTerms
{
    // Only variants attested in the current Russian/Tatar campaign. These
    // are lookups, not suffix rules. For instance, сөйләшербез contains өй
    // but does not introduce the word for home.
    private static readonly Dictionary<string, string[]> Forms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["әби"] = ["әбиең"],
        ["урман"] = ["урманга", "урмана", "урману", "урмане"],
        ["өй"] = ["өйдә", "өйгә"],
        ["юл"] = ["юлдан", "юлга", "юлда"],
        ["зират"] = ["зирата", "зирате", "зирату", "зиратом"],
        ["хәзрәт"] = ["хәзрәтом", "хәзрәту", "хәзрәта"]
    };

    internal static bool TryFind(string text, string term, out int start, out int length)
    {
        start = -1;
        length = 0;
        if (string.IsNullOrEmpty(term) || string.IsNullOrEmpty(text)) return false;
        var offset = 0;
        while ((start = text.IndexOf(term, offset, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            offset = start + term.Length;
            if (start > 0 && IsWord(text[start-1])) continue;
            while (offset < text.Length && IsWord(text[offset])) offset++;
            var printed = text.AsSpan(start, offset-start);
            if (printed.Length == term.Length)
            {
                length = printed.Length;
                return true;
            }
            if (!Forms.TryGetValue(term, out var variants)) continue;
            foreach (var form in variants)
            {
                if (!printed.Equals(form, StringComparison.OrdinalIgnoreCase)) continue;
                length = printed.Length;
                return true;
            }
        }
        return false;
    }

    private static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_'
        || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark;
}

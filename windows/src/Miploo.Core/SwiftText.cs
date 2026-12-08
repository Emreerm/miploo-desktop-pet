namespace Miploo.Core;

/// <summary>Foundation's <c>CharacterSet.whitespacesAndNewlines</c>, which the Swift core uses to trim and split
/// names. Probed with <c>swiftc</c> over every scalar: it is Unicode White_Space (what
/// <see cref="char.IsWhiteSpace(char)"/> tests) plus U+200B ZERO WIDTH SPACE, 26 scalars, all in the BMP, so testing
/// UTF-16 units is exact.</summary>
internal static class SwiftText
{
    private const char ZeroWidthSpace = '\u200B';

    /// <summary>True when <paramref name="c"/> is in Foundation's <c>whitespacesAndNewlines</c>.</summary>
    public static bool IsWhitespaceOrNewline(char c) => char.IsWhiteSpace(c) || c == ZeroWidthSpace;

    /// <summary>Swift <c>trimmingCharacters(in: .whitespacesAndNewlines)</c>.</summary>
    public static string TrimWhitespaceAndNewlines(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var start = 0;
        var end = text.Length;
        while (start < end && IsWhitespaceOrNewline(text[start]))
        {
            start++;
        }
        while (end > start && IsWhitespaceOrNewline(text[end - 1]))
        {
            end--;
        }
        return text[start..end];
    }
}

namespace Miploo.Core;

/// <summary>A line kept as its key and arguments rather than as finished text, so a notice stored now is shown
/// in the language current when it is drawn. <see cref="Verbatim"/> holds text that is never translated, such as
/// a file name. Immutable, with value equality (key, arguments in order, or the verbatim text), as Swift's
/// synthesized <c>Equatable</c>.</summary>
public sealed class LocalizedText : IEquatable<LocalizedText>
{
    /// <summary>A format argument: Swift <c>.int(Int)</c> (64-bit) or <c>.text(String)</c>.</summary>
    public abstract record Argument
    {
        private Argument()
        {
        }

        internal abstract object Value { get; }

        public sealed record Int(long Number) : Argument
        {
            internal override object Value => Number;
        }

        public sealed record Text(string Content) : Argument
        {
            internal override object Value => Content;
        }
    }

    private readonly L10n.Key? _key;
    private readonly Argument[] _arguments;
    private readonly string? _verbatim;

    private LocalizedText(L10n.Key? key, Argument[] arguments, string? verbatim)
    {
        _key = key;
        _arguments = arguments;
        _verbatim = verbatim;
    }

    public static LocalizedText Key(L10n.Key key, params Argument[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        foreach (var argument in arguments)
        {
            ArgumentNullException.ThrowIfNull(argument, nameof(arguments));
        }
        return new LocalizedText(key, [.. arguments], null);
    }

    public static LocalizedText Verbatim(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new LocalizedText(null, [], text);
    }

    /// <summary>The text in <paramref name="language"/> (<c>null</c> means <see cref="L10n.CurrentLanguage"/>).
    /// Verbatim text is returned as is, never formatted.</summary>
    public string String(string? language = null)
    {
        if (_key is not { } key)
        {
            return _verbatim!;
        }
        if (_arguments.Length == 0)
        {
            return L10n.String(key, language);
        }
        return L10n.Format(key, language, [.. _arguments.Select(argument => argument.Value)]);
    }

    public bool Equals(LocalizedText? other) =>
        other is not null
        && _key == other._key
        && string.Equals(_verbatim, other._verbatim, StringComparison.Ordinal)
        && _arguments.SequenceEqual(other._arguments);

    public override bool Equals(object? obj) => Equals(obj as LocalizedText);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(_key);
        hash.Add(_verbatim, StringComparer.Ordinal);
        foreach (var argument in _arguments)
        {
            hash.Add(argument);
        }
        return hash.ToHashCode();
    }

    public static bool operator ==(LocalizedText? left, LocalizedText? right) =>
        left is null ? right is null : left.Equals(right);

    public static bool operator !=(LocalizedText? left, LocalizedText? right) => !(left == right);
}

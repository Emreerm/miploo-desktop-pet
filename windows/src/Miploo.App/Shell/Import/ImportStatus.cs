namespace Miploo.App.Shell.Import;

/// <summary>The symbol beside a footer line (ImportWindow.swift:423-480): <see cref="Warning"/> the orange triangle,
/// <see cref="Attention"/> the grey exclamation circle, <see cref="Info"/> the grey info circle, <see cref="Success"/>
/// the green check, <see cref="Hidden"/> the crossed eye.</summary>
public enum ImportStatusSymbol
{
    Warning,
    Attention,
    Info,
    Success,
    Hidden,
}

/// <summary>One line of the import window's footer status, already in the language asked for.</summary>
public sealed record ImportStatusLine(string Text, ImportStatusSymbol Symbol);

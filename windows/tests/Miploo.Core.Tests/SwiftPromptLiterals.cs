using System.Text.RegularExpressions;

namespace Miploo.Core.Tests;

/// <summary>Rebuilds the prompts from the Swift source of truth, <c>Sources/ScreenPetCore/Prompts.swift</c>
/// (linked into the test output), by applying Swift's multi-line literal rules: the content starts on the line
/// after the opening <c>"""</c>, the closing delimiter's indentation is stripped from every line, whitespace-only
/// lines become empty, and the line break before the closing delimiter is not part of the string. The few
/// interpolations are filled in the way the Swift functions fill them.</summary>
internal static partial class SwiftPromptLiterals
{
    private static readonly Lazy<Parsed> Source = new(Parse);

    public static string SourcePath => Path.Combine(AppContext.BaseDirectory, "Swift", "Prompts.swift");

    public static string Grid => Source.Value.Grid;

    public static string Full(PetAction action) =>
        Source.Value.Full
            .Replace(@"\(animationSection(for: action))", Section(action), StringComparison.Ordinal)
            .Replace(@"\(placementRule(for: action))", Placement(action), StringComparison.Ordinal)
            .Replace(@"\(frames)", Frames(action), StringComparison.Ordinal);

    public static string FollowUp(PetAction action) =>
        Source.Value.FollowUp
            .Replace(FallClause, action == PetAction.Fall ? " " + Placement(PetAction.Fall) : "", StringComparison.Ordinal)
            .Replace(@"\(action.expectedFrameCount)", Frames(action), StringComparison.Ordinal)
            .Replace(@"\(animationSection(for: action))", Section(action), StringComparison.Ordinal);

    private const string FallClause = @"\(action == .fall ? "" "" + placementRule(for: .fall) : """")";

    private static string Frames(PetAction action) =>
        action.ExpectedFrameCount.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string Placement(PetAction action) =>
        action == PetAction.Fall ? Source.Value.FallPlacement : Source.Value.Placement;

    private static string Section(PetAction action) =>
        Source.Value.Sections[action].Replace(@"\(frames)", Frames(action), StringComparison.Ordinal);

    private sealed record Parsed(
        string Grid,
        string Full,
        string FollowUp,
        string Placement,
        string FallPlacement,
        IReadOnlyDictionary<PetAction, string> Sections);

    private static Parsed Parse()
    {
        if (!File.Exists(SourcePath))
        {
            throw new FileNotFoundException("Prompts.swift is not in the test output.", SourcePath);
        }
        var source = File.ReadAllText(SourcePath).ReplaceLineEndings("\n");
        var literals = MultiLineLiterals(source);
        // In file order: grid, full, followUp, placementRule (ground), then one section per action.
        if (literals.Count != 12)
        {
            throw new InvalidDataException($"Expected 12 multi-line literals in Prompts.swift, found {literals.Count}.");
        }
        var sections = new Dictionary<PetAction, string>();
        foreach (var literal in literals.Skip(4))
        {
            var header = literal.Split('\n')[0];
            var action = header switch
            {
                "ANIMATION: WALK CYCLE" => PetAction.Walk,
                "ANIMATION: RUN CYCLE" => PetAction.Run,
                "ANIMATION: IDLE" => PetAction.Idle,
                "ANIMATION: SIT" => PetAction.Sit,
                "ANIMATION: STRETCH" => PetAction.Stretch,
                "ANIMATION: SLEEP" => PetAction.Sleep,
                "ANIMATION: FALL" => PetAction.Fall,
                "ANIMATION: PETTED" => PetAction.Petted,
                _ => throw new InvalidDataException($"Unknown animation section: {header}"),
            };
            sections.Add(action, literal);
        }
        var fall = FallPlacementLiteral().Match(source);
        if (!fall.Success)
        {
            throw new InvalidDataException("The fall placement rule was not found in Prompts.swift.");
        }
        return new Parsed(literals[0], literals[1], literals[2], literals[3], fall.Groups[1].Value, sections);
    }

    /// <summary>Every <c>"""</c> literal's value, in file order.</summary>
    private static List<string> MultiLineLiterals(string source)
    {
        var literals = new List<string>();
        List<string>? body = null;
        foreach (var line in source.Split('\n'))
        {
            var trimmed = line.Trim();
            if (body is null)
            {
                if (trimmed.EndsWith("\"\"\"", StringComparison.Ordinal))
                {
                    body = [];
                }
                continue;
            }
            if (trimmed == "\"\"\"")
            {
                var indentation = line[..line.IndexOf('"', StringComparison.Ordinal)];
                literals.Add(string.Join('\n', body.Select(content => Dedent(content, indentation))));
                body = null;
                continue;
            }
            body.Add(line);
        }
        return literals;
    }

    private static string Dedent(string line, string indentation)
    {
        if (line.Trim().Length == 0)
        {
            return "";
        }
        if (!line.StartsWith(indentation, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Line is less indented than its closing delimiter: {line}");
        }
        return line[indentation.Length..];
    }

    [GeneratedRegex("return \"(The character is the same size in every frame, in mid-air[^\"]*)\"")]
    private static partial Regex FallPlacementLiteral();
}

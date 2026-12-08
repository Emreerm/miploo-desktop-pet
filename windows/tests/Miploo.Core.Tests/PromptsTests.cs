using System.Globalization;

namespace Miploo.Core.Tests;

public sealed class PromptsTests
{
    [Fact]
    public void FullPromptStatesFrameCount()
    {
        foreach (var action in PetAction.AllCases)
        {
            Assert.True(
                Prompts.Full(action).Contains($"exactly {action.ExpectedFrameCount} frames", StringComparison.Ordinal),
                $"{action} prompt must state its frame count");
        }
    }

    [Fact]
    public void FullPromptHasBackgroundRules()
    {
        foreach (var action in PetAction.AllCases)
        {
            var prompt = Prompts.Full(action);
            Assert.True(prompt.Contains("#FF00FF", StringComparison.Ordinal), action.ToString());
            Assert.True(prompt.Contains("No ground, no shadow", StringComparison.Ordinal), action.ToString());
        }
    }

    [Fact]
    public void FullPromptHasFidelityRules()
    {
        foreach (var action in PetAction.AllCases)
        {
            Assert.True(Prompts.Full(action).Contains("Do NOT make it chibi", StringComparison.Ordinal), action.ToString());
        }
    }

    [Fact]
    public void EachActionHasItsOwnSection()
    {
        var prompts = PetAction.AllCases.Select(Prompts.Full).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(PetAction.AllCases.Count, prompts.Count);
    }

    /// <summary>Swift's <c>count</c> is grapheme clusters; the prompts are ASCII, so the text-element count is
    /// the same.</summary>
    [Fact]
    public void FollowUpIsShortAndKeepsCharacter()
    {
        foreach (var action in PetAction.AllCases)
        {
            var prompt = Prompts.FollowUp(action);
            Assert.True(prompt.Contains("Same character", StringComparison.Ordinal), action.ToString());
            Assert.True(prompt.Contains($"exactly {action.ExpectedFrameCount} frames", StringComparison.Ordinal),
                action.ToString());
            Assert.True(new StringInfo(prompt).LengthInTextElements < 900, action.ToString());
        }
    }

    [Fact]
    public void StretchIsNotALoop()
    {
        Assert.Contains("played once", Prompts.Full(PetAction.Stretch), StringComparison.Ordinal);
        Assert.Contains("seamless loop", Prompts.Full(PetAction.Walk), StringComparison.Ordinal);
    }

    [Fact]
    public void GridPromptDescribesEightRows()
    {
        Assert.Contains("exactly 8 rows and 6 columns", Prompts.Grid, StringComparison.Ordinal);
        Assert.Contains("7. FALL", Prompts.Grid, StringComparison.Ordinal);
        Assert.Contains("8. PETTED", Prompts.Grid, StringComparison.Ordinal);
        Assert.Contains("#FF00FF", Prompts.Grid, StringComparison.Ordinal);
    }

    /// <summary>The prototype file is linked from <c>docs/prototype</c> into the test output.</summary>
    [Fact]
    public void GridPromptMatchesPrototypeFile()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Prototype", "prompt-grid-v2.txt");
        Assert.True(File.Exists(path), $"missing {path}");
        var text = File.ReadAllText(path).ReplaceLineEndings("\n");
        if (text.EndsWith('\n'))
        {
            text = text[..^1];
        }
        Assert.Equal(text, Prompts.Grid);
    }

    [Fact]
    public void FallPromptIsNotRunning()
    {
        Assert.Contains("NOT running", Prompts.Full(PetAction.Fall), StringComparison.Ordinal);
    }

    [Fact]
    public void FallPromptHasNoBaseline()
    {
        Assert.DoesNotContain("baseline", Prompts.Full(PetAction.Fall), StringComparison.Ordinal);
        Assert.Contains("mid-air", Prompts.Full(PetAction.Fall), StringComparison.Ordinal);
        Assert.DoesNotContain("baseline", Prompts.FollowUp(PetAction.Fall), StringComparison.Ordinal);
        Assert.Contains("mid-air", Prompts.FollowUp(PetAction.Fall), StringComparison.Ordinal);
        Assert.Contains("baseline", Prompts.Full(PetAction.Walk), StringComparison.Ordinal);
    }

    [Fact]
    public void PettedPromptHasNoHand()
    {
        Assert.Contains("No hand", Prompts.Full(PetAction.Petted), StringComparison.Ordinal);
    }

    [Fact]
    public void MenuPromptIsFullBeforeAnyImport()
    {
        Assert.Equal(Prompts.Full(PetAction.Sit),
            Prompts.MenuPrompt(PetAction.Sit, hasImportedActions: false, fullRequested: false));
    }

    [Fact]
    public void MenuPromptIsFollowUpAfterAnImport()
    {
        Assert.Equal(Prompts.FollowUp(PetAction.Sit),
            Prompts.MenuPrompt(PetAction.Sit, hasImportedActions: true, fullRequested: false));
    }

    [Fact]
    public void MenuPromptIsFullWhenRequested()
    {
        Assert.Equal(Prompts.Full(PetAction.Sit),
            Prompts.MenuPrompt(PetAction.Sit, hasImportedActions: true, fullRequested: true));
    }

    // Windows only: character-for-character equality with the Swift literals.

    [Fact]
    public void GridPromptIsTheSwiftLiteral()
    {
        Assert.Equal(SwiftPromptLiterals.Grid, Prompts.Grid);
    }

    [Fact]
    public void FullPromptsAreTheSwiftLiterals()
    {
        foreach (var action in PetAction.AllCases)
        {
            Assert.Equal(SwiftPromptLiterals.Full(action), Prompts.Full(action));
        }
    }

    [Fact]
    public void FollowUpPromptsAreTheSwiftLiterals()
    {
        foreach (var action in PetAction.AllCases)
        {
            Assert.Equal(SwiftPromptLiterals.FollowUp(action), Prompts.FollowUp(action));
        }
    }

    /// <summary>Prompts are pasted into ChatGPT; a Windows checkout with CRLF line endings must not change
    /// them, and no interpolation may be left unfilled.</summary>
    [Fact]
    public void PromptsUseLineFeedsAndHaveNoLeftoverInterpolation()
    {
        var prompts = PetAction.AllCases.SelectMany(action => new[] { Prompts.Full(action), Prompts.FollowUp(action) })
            .Append(Prompts.Grid);
        foreach (var prompt in prompts)
        {
            Assert.DoesNotContain("\r", prompt, StringComparison.Ordinal);
            Assert.DoesNotContain(@"\(", prompt, StringComparison.Ordinal);
            Assert.DoesNotContain("{", prompt, StringComparison.Ordinal);
            Assert.False(prompt.EndsWith('\n'));
            Assert.False(prompt.StartsWith('\n'));
        }
    }
}

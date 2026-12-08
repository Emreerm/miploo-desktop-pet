using System.Globalization;

namespace Miploo.Core;

/// <summary>Where a bubble is in its life (Swift <c>SpeechSession.Phase</c>).</summary>
public enum SpeechPhaseKind
{
    PopIn,
    Typing,
    Holding,
    Closed,
}

/// <summary>Swift <c>enum Phase { popIn, typing(visible: Int), holding, closed }</c>. <see cref="Visible"/> is the
/// number of characters shown while typing and 0 otherwise.</summary>
public readonly record struct SpeechPhase(SpeechPhaseKind Kind, int Visible)
{
    public static SpeechPhase PopIn => new(SpeechPhaseKind.PopIn, 0);

    public static SpeechPhase Holding => new(SpeechPhaseKind.Holding, 0);

    public static SpeechPhase Closed => new(SpeechPhaseKind.Closed, 0);

    public static SpeechPhase Typing(int visible) => new(SpeechPhaseKind.Typing, visible);
}

/// <summary>The life of one shown line: a pixel pop-in, a typewriter reveal, a hold for reading, then closed.</summary>
public readonly record struct SpeechSession
{
    public const double CharactersPerSecond = 30;
    public const double PopInDuration = 0.08;
    public const double MaximumLife = 5;

    /// <summary>Reading time after the last character: a base plus a little per character.</summary>
    private const double HoldBase = 1.8;
    private const double HoldPerCharacter = 0.05;

    private readonly double _start;

    /// <summary>Characters (grapheme clusters, Swift <c>count</c>; not UTF-16 units) in <see cref="Text"/>.</summary>
    private readonly int _count;

    public SpeechSession(string text, SpeechEvent speechEvent, double start)
    {
        ArgumentNullException.ThrowIfNull(text);
        Text = text;
        Event = speechEvent;
        _start = start;
        _count = new StringInfo(text).LengthInTextElements;
    }

    public string Text { get; }

    public SpeechEvent Event { get; }

    private double TypingStart => _start + PopInDuration;

    private double TypingEnd => TypingStart + _count / CharactersPerSecond;

    /// <summary>When the bubble closes; never more than <see cref="MaximumLife"/> after the start.</summary>
    public double End => SwiftMath.Min(TypingEnd + HoldBase + HoldPerCharacter * _count, _start + MaximumLife);

    public SpeechPhase Phase(double now)
    {
        if (now >= End)
        {
            return SpeechPhase.Closed;
        }
        if (now < TypingStart)
        {
            return SpeechPhase.PopIn;
        }
        if (now < TypingEnd)
        {
            var typed = (int)Math.Floor((now - TypingStart) * CharactersPerSecond) + 1;
            return SpeechPhase.Typing(Math.Min(_count, typed));
        }
        return SpeechPhase.Holding;
    }

    /// <summary>False ends the bubble at once: bubbles off, pet hidden or unloaded, or a drag began for any event but
    /// <c>PickedUp</c>.</summary>
    public bool Survives(bool isEnabled, bool isPetShown, bool isDragging) =>
        isEnabled && isPetShown && (!isDragging || Event == SpeechEvent.PickedUp);
}

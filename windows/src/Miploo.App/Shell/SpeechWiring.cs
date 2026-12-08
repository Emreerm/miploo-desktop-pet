using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary>A pet's speech bubble window as the coordinator sees it. The real one is <c>Views.BubbleWindow</c>; tests
/// use a fake.</summary>
public interface IBubbleWindow
{
    /// <summary>Shows <paramref name="frame"/> (position, size, bitmap) without activating the window, or hides the
    /// window for null; does nothing when the frame equals the last one applied.</summary>
    void Apply(BubbleFrame? frame);

    /// <summary>Closes the window for good and releases its bitmaps.</summary>
    void CloseBubble();
}

public interface IBubbleWindowFactory
{
    /// <summary>A hidden window for <paramref name="speech"/>'s bubble. The window draws through
    /// <see cref="PetSpeech.Render"/> and reports anything that throws inside it to <paramref name="onFailure"/>.</summary>
    IBubbleWindow Create(PetSpeech speech, Action<Exception> onFailure);
}

/// <summary>What the coordinator needs to make pets speak (Swift: <c>PetCoordinator</c>'s <c>speechFloor</c>, the
/// controllers' <c>settings.speechBubbles</c>, <c>hour</c> and <c>L10n.currentLanguage</c>).</summary>
/// <param name="Windows">Makes each pet's bubble window, lazily on its first bubble.</param>
/// <param name="Resources">The shared sprite and font; the owner disposes it after <c>PetCoordinator.Stop</c>.</param>
/// <param name="BubblesOn">The <c>speechBubbles</c> setting, launch option first; read every tick.</param>
/// <param name="Hour">The local hour 0-23 (an injected clock; presence and the day part come in Task 5).</param>
/// <param name="Language">The language code for the lines (<see cref="L10n.CurrentLanguage"/> in the app).</param>
/// <param name="DemoSpeech"><c>--demo-speech</c>: a line every pet tries to say <see cref="PetSpeech.DemoSpeechDelay"/>
/// after it starts (the floor lets one of them); null for none.</param>
public sealed record SpeechWiring(
    IBubbleWindowFactory Windows,
    BubbleResources Resources,
    Func<bool> BubblesOn,
    Func<long> Hour,
    Func<string> Language,
    string? DemoSpeech = null);

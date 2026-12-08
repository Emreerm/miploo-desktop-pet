using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary>The one bubble allowed across all pets (Swift <c>SpeechFloor</c>, PetController+Speech.swift:6-10). The
/// coordinator owns one and hands it to every pet's <see cref="PetSpeech"/>; each pet claims it under its library id.
/// Interactive events (petted, picked up, landed) take it from another pet (<see cref="SpeechArbiter.Take"/>); the
/// pet that lost it finds out through <see cref="SpeechArbiter.Holds"/> on its next tick and closes its bubble.</summary>
/// <remarks>
/// <para>The first-run tour's sticky bubble sits outside the floor on the Mac (PetController+Speech.swift:32-36). The
/// tour is a later plan: nothing here knows about it, and <see cref="PetSpeech"/> marks where it branches off.</para>
/// <para>Not thread-safe: UI thread only, like the Swift <c>@MainActor</c> class.</para>
/// </remarks>
public sealed class SpeechFloor
{
    public SpeechArbiter Arbiter { get; } = new();
}

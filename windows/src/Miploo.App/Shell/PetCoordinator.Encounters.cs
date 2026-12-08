using Avalonia.Input;
using Miploo.App.Platform;
using Miploo.Core;

namespace Miploo.App.Shell;

// Encounters between pets, stepped after every pet stepped.
public sealed partial class PetCoordinator
{
    /// <summary>Encounters between pets; null without <see cref="EncounterWiring"/>.</summary>
    internal Encounters? Encounters => _encounters;

    /// <summary>Swift <c>stepEncounters(now:)</c> with this tick's presence (monotonic <paramref name="now"/>). Never
    /// throws.</summary>
    private void StepEncounters(double monotonicNow)
    {
        if (_encounters is null || _encounterWiring is null)
        {
            return;
        }
        var pets = _entries
            // The tour's guide is never a candidate, and one that became the guide mid-greeting leaves it
            // (PetCoordinator+Encounters.swift:51-53, 82-84), as a pet that is not shown does.
            .Select(entry => new EncounterPet(entry.Id, entry.Controller, entry.Speech,
                IsShown(entry) && entry.Id != TourGuide))
            .ToArray();
        var now = PetNow(monotonicNow);
        try
        {
            var speech = _speech;
            var view = new EncounterView(pets, _space, _presence?.Current.IsAway ?? false,
                BubblesOn: speech?.BubblesOn() ?? false,
                Language: Language(monotonicNow),
                Hour: _presence?.Current.Hour ?? 12,
                CanDraw: speech is null ? _ => false : speech.Resources.CanDraw,
                Names: _names,
                SpeechFloor: _floor,
                Say: (id, speechEvent, pool) => Say(id, speechEvent, pool));
            _encounters.Step(now, view);
        }
        catch (Exception error)
        {
            var what = $"{error.GetType().Name}: {error.Message}";
            _errors.Report($"encounters|{error.GetType().Name}", FormattableString.Invariant($"encounters: greeting abandoned after an error ({what})"));
            _encounters.Abandon(pets, now);
        }
    }
}

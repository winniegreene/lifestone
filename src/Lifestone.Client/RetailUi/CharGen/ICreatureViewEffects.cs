using Lifestone.Client.Audio;
using Lifestone.Data.Effects;

namespace Lifestone.Client.RetailUi.CharacterCreation;

/// <summary>
/// A creature view whose copy plays its effects as retail's creature mode plays them (<c>CreatureMode::Render</c>, 11.6096 0x00452A10): the Setup's default script's particles, drawn in the view, and the animation's sound
/// hooks, heard from the view's camera (docs/retail-ui.md section 23, "The re-ask, the creature view and the words"). The host's binder asks for both each frame the view shows.
/// </summary>
public interface ICreatureViewEffects
{
    /// <summary>The copy's effects (its default script, its animation hooks), whose particles the host draws in the view; null while there is no copy.</summary>
    EffectObject? Effects { get; }

    /// <summary>
    /// The sounds the copy's hooks asked for since the last call, played through <paramref name="sink"/> from where the copy stands relative to the view's camera, or dropped with a null sink (the view hidden, or no
    /// sound player). Returns how many sound hooks were routed (a SoundTable hook on a copy with no sound table plays nothing).
    /// </summary>
    int PlaySounds(ISoundSink? sink);
}

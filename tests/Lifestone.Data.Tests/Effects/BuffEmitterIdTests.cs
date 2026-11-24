using DatReaderWriter.Enums;
using Lifestone.Data.Animation;
using Lifestone.Data.Effects;
using Lifestone.Data.Magic;

namespace Lifestone.Data.Tests.Effects;

/// <summary>
/// The creature buffs' orbs and the cast gestures' hand sparks share emitter id 1 (M5 D100). Retail's <c>ParticleManager::CreateParticleEmitter</c> (11.6096 0x0051C1F0) destroys the emitter
/// holding an id before it makes the new one, so the next cast's gesture removes the orbs at its first frame. Kept as retail on purpose (owner decision M5 D100): the orbs play out when
/// casts are spaced as they were in early retail, and are cut short at the faster buffing pace of late retail, which the autopilot's cast pace matches. Not a glitch.
/// </summary>
public sealed class BuffEmitterIdTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint HumanTable = 0x34000004;

    /// <summary>A talisman cast gesture of the human motion table: hand sparks as emitters 1 to 4 at frame 0.</summary>
    private const uint Gesture = 0x03000596;

    [RequiresDatsFact]
    public void The_next_cast_gesture_removes_the_Strength_Self_orbs_as_retail_does()
    {
        var fx = new EffectObject(new DatEffectSource(fixture.Dats), new RetailRandom(3), HumanTable);
        var parts = Enumerable.Repeat(AcFrame.Identity, 20).ToArray(); // the gesture's sparks hang from parts 12 and 15
        fx.SetPlacement(0, AcFrame.Identity, parts);
        Assert.Equal(0x33000047u, fx.PlayScript(PlayScript.AttribUpRed, 1f)); // ACE's intensity for the levels VI and VII the mage casts
        fx.Update(1 / 30.0, AcFrame.Identity, parts); // the script's hook runs: 100 orbs at once, as emitter 1
        var orbs = Assert.Single(fx.Particles.Emitters);
        Assert.Equal(1u, orbs.Id);
        Assert.Equal(100, orbs.NumParticles);

        var first = new DatAnimationSource(fixture.Dats).GetAnimation(Gesture)!.PartFrames[0].Hooks;
        Assert.Contains(first.OfType<CreateParticleHook>(), h => h.EmitterId == 1);
        foreach (var hook in first)
        {
            fx.QueueAnimHook(hook);
        }

        fx.Update(2 / 30.0, AcFrame.Identity, parts);
        Assert.DoesNotContain(orbs, fx.Particles.Emitters); // gone with their 2.5 s mostly unplayed
        Assert.True(fx.Particles.TryGet(1, out var holder));
        Assert.NotEqual(orbs.Info.Id, holder!.Info.Id); // id 1 is the gesture's sparks now
    }

    /// <summary>Strength Other VI, spell 1337: a creature buff the bot casts on her.</summary>
    private const uint BotBuff = 1337;

    /// <summary>Focus Self VI, spell 1426: a buff of her own pass.</summary>
    private const uint HerBuff = 1426;

    /// <summary>
    /// The owner's case: the bot's buff lands on her, then she casts. The bot's orbs and her own effects share her one
    /// ParticleManager, so her gesture's sparks, and then her own buff's orbs, each take emitter id 1 from the one before.
    /// Retail's <c>ParticleManager::CreateParticleEmitter</c> (11.6096 0x0051C1F0) does the same.
    /// </summary>
    [RequiresDatsFact]
    public void Her_own_cast_takes_id_1_from_the_bot_s_orbs_on_her_as_retail_does()
    {
        var resolver = SpellVisualResolver.Create(fixture.Dats, world: null);
        var human = VisualObject.HumanMale(fixture.Dats);
        Assert.Equal(HumanTable, human.PhysicsScriptTableId);
        var bot = resolver.Resolve(BotBuff, human, human).TargetEffect!;
        var hers = resolver.Resolve(HerBuff, human, human).TargetEffect!;
        Assert.NotEqual(0u, bot.ScriptId);
        Assert.NotEqual(0u, hers.ScriptId);
        Assert.Single(bot.EmitterInfoIds);
        Assert.Single(hers.EmitterInfoIds);

        var fx = new EffectObject(new DatEffectSource(fixture.Dats), new RetailRandom(3), HumanTable);
        var parts = Enumerable.Repeat(AcFrame.Identity, 20).ToArray();
        fx.SetPlacement(0, AcFrame.Identity, parts);
        Assert.True(fx.PlayScriptId(bot.ScriptId));
        var frame = 1;
        fx.Update(frame / 30.0, AcFrame.Identity, parts);
        var orbs = Assert.Single(fx.Particles.Emitters);
        Assert.Equal(1u, orbs.Id);
        Assert.Equal(bot.EmitterInfoIds[0], orbs.Info.Id);

        // Her gesture's first frame: the bot's orbs go at once.
        foreach (var hook in new DatAnimationSource(fixture.Dats).GetAnimation(Gesture)!.PartFrames[0].Hooks)
        {
            fx.QueueAnimHook(hook);
        }

        fx.Update(++frame / 30.0, AcFrame.Identity, parts);
        Assert.DoesNotContain(orbs, fx.Particles.Emitters);
        Assert.True(fx.Particles.TryGet(1, out var sparks));
        Assert.NotEqual(bot.EmitterInfoIds[0], sparks!.Info.Id);

        // Her own buff lands: its orbs take id 1 from the sparks. Bounded wait: the scripts queue, 10 s at 30 frames a second.
        Assert.True(fx.PlayScriptId(hers.ScriptId));
        const int lastFrame = 300;
        while (frame < lastFrame && !(fx.Particles.TryGet(1, out var holder) && holder!.Info.Id == hers.EmitterInfoIds[0]))
        {
            fx.Update(++frame / 30.0, AcFrame.Identity, parts);
        }

        Assert.True(frame < lastFrame, "her buff's orbs never took emitter id 1 within 10 s");
        Assert.DoesNotContain(sparks, fx.Particles.Emitters);
        Assert.DoesNotContain(orbs, fx.Particles.Emitters);
    }
}

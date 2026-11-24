using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The wear judge's hand-copied reads (<see cref="SelfEquipJudge.WithCaster"/>, <see cref="SelfEquipJudge.WithWear"/>, <see cref="SelfEquipJudge.Context(IGearSkills)"/>): the pin read (<see cref="SelfEquipJudge.Pinned"/>) rides
/// through every copy into the score's context, as the lit pieces and the great-cantrip read do, so the trip's judge and the loot judge never lose it.
/// </summary>
public sealed class SelfEquipJudgeCopyTests
{
    private sealed class NoSkills : IGearSkills
    {
        public int Level => 1;

        public int AdvancementClass(uint skill) => 0;

        public int? Current(uint skill) => null;

        public int? Base(uint skill) => null;

        public int? VitalMax(uint vital) => null;
    }

    [Fact]
    public void The_pin_read_survives_every_copy_of_the_judge_into_its_context()
    {
        Func<uint, bool> pinned = guid => guid == 0x80000101;
        Func<uint, bool> lit = _ => false;
        var judge = new SelfEquipJudge([], 0, _ => null) { Pinned = pinned, LitBy = lit };
        var wear = new WearTerms(LadderLoader.WarMage.WearScore, CasterTerms.Default, 63, null, ArmourLines.None);

        var copied = judge.WithCaster(CasterTerms.Default).WithWear(wear);
        Assert.Same(pinned, copied.Pinned);
        Assert.Same(pinned, judge.WithWear(wear).WithCaster(CasterTerms.Default).Pinned);
        Assert.Same(lit, copied.LitBy); // the copy's existing reads, beside it

        Assert.Same(pinned, copied.Context(new NoSkills()).Pinned);
        Assert.Same(pinned, copied.Context(new NoSkills(), []).Pinned); // the caster pick's context too
        Assert.Null(new SelfEquipJudge([], 0, _ => null).WithWear(wear).Context(new NoSkills()).Pinned); // a judge of no session reads none
    }
}

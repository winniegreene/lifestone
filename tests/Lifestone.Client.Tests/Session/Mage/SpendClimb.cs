using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// A ladder's character that has spent by the live rules since its creation: <see cref="LevelUpSpend"/> run at every level over the scripted ACE, on the retail tables, from the stats and the credits its creation leaves.
/// The harness reads no burden, so there is no Strength floor. What is worn (<see cref="Pieces"/>) has no appraisal, so the health floor asks the rung's unarmoured want.
/// </summary>
internal sealed class SpendClimb
{
    private const uint FirstPiece = 0x80000900;
    private readonly XpSpendRuleTests.Server _server;
    private readonly bool _trips;
    private readonly int _more;
    private int _worn;

    /// <param name="dats">The dats.</param>
    /// <param name="policy">How the character plays.</param>
    /// <param name="bot">The buff bot's profile that covers its lines, or null for none.</param>
    /// <param name="book">True: its spellbook holds every scroll of the scrivener catalog, its role's own lines among them, from the start. False (the default): an empty one.</param>
    /// <param name="trips">True: at each level it learns the scrolls the spell plan calls a trip for, as its trips do.</param>
    /// <param name="more">The pieces it wears beside its <see cref="Pieces"/>.</param>
    /// <param name="helm">True: the Pathwarden Helm (weenie 33607) casts its Focus Self II and Willpower Self II on it.</param>
    public SpendClimb(DatSet dats, CharacterPolicy policy, BuffBotProfile? bot, bool book = false, bool trips = false, int more = 0, bool helm = false)
    {
        (_trips, _more) = (trips, more);
        Table = XpTableData.Load(dats);
        Creation = ClimberCreateScenario.PlanOf(policy.Role, dats, bot is not null);
        var intent = MageTemplate.ClimberCreationIntent("Climber", HeadlessCharacter.RetailSkillClasses(dats), Creation, policy);
        var start = new Dictionary<uint, uint>
        {
            [MageTemplate.Strength] = intent.Strength, [MageTemplate.Endurance] = intent.Endurance, [MageTemplate.Coordination] = intent.Coordination,
            [MageTemplate.Quickness] = intent.Quickness, [MageTemplate.Focus] = intent.Focus, [MageTemplate.Self] = intent.Self,
        };
        H = new ActionHarness();
        H.Present();
        H.State.Policy = policy;
        BuffBotCover.For(H.State).Set(bot is not null, "the test's", bot);
        _server = new XpSpendRuleTests.Server(
            H, 0, 0, table: Table, attributeStart: id => start[id],
            ints: new Dictionary<uint, int>
            {
                [PlayerQualities.LevelProperty] = 1,
                [PlayerQualities.AvailableSkillCreditsProperty] = Creation.Left,
                [SkillRules.JackOfAllTradesProperty] = 1, // an Aluvian is born with it (SetInnateAugmentations, PlayerFactory.cs @95ef426d)
            },
            sheet: [.. intent.SkillAdvancementClasses.Select((c, id) => Created((uint)id, c)).Where(s => s.AdvancementClass > 0)]);
        View = new XpSpendRuleTests.View(H, SpellTableData.Load(dats).Spells);
        foreach (var spell in book ? ScrivenerCatalog.Default.Spells.Concat(ScrivenerCatalog.Default.RoleSpells.Where(s => policy.Role.Casts([s.SpellId]))) : [])
        {
            H.State.Self.Spellbook.Learn(spell.SpellId);
        }

        if (helm)
        {
            On(1422, -1);
            On(1446, -1);
        }
    }

    /// <summary>A spell on the character, as ACE's 0x02C2 brings it; a worn piece's own has no end (-1 seconds).</summary>
    public void On(uint id, double seconds)
    {
        var (spell, mod) = (View.Spell(id)!, BuffStatMods.BySpell[id]);
        var on = new EnchantmentDesc((ushort)id, 1, (ushort)spell.Category, 0, spell.Power, 0, seconds, FirstPiece, 0f, 0f, 0, mod.Type, mod.Key, (float)mod.Value, 0, EnchantmentBucket.Additive);
        H.R.Reducer.OnMagicUpdateEnchantment(H.R.Context, new GameEventHeader(ActionHarness.Amy, 1, GameEventTypes.MagicUpdateEnchantment), new MagicUpdateEnchantmentEvent(on));
    }

    /// <summary>
    /// The worn pieces an armour line is charged for at a level: what a climber's own Impenetrability named in cache/m6/sprint/run-fresh-m6r19/one-window.log (4 at levels 10 to 25, 7 at 27 to 50, 9 at 52 to 86, 10 at 89). A shield is
    /// none of them: it lies in the pack while the wand is in the hand (<see cref="ArmourBuffLedger.PiecesCharged"/>).
    /// </summary>
    /// <param name="level">The level.</param>
    public static int Pieces(int level) => level < 27 ? 4 : level < 52 ? 7 : level < 89 ? 9 : 10;

    public ActionHarness H { get; }

    /// <summary>The session as the spend sees it, with the retail spell table.</summary>
    public XpSpendRuleTests.View View { get; }

    public XpTableData Table { get; }

    public MageTemplate.ClimberCreationPlan Creation { get; }

    public PlayerQualities Qualities => H.State.Self.Qualities;

    public XpSpendRuleTests.Server Server => _server;

    /// <summary>The wield goals its errands have, read at each spend, or null for none.</summary>
    public Func<WieldSpendFacts?>? Wield { get; init; }

    /// <summary>The roll one of its errands makes, read at each spend, or null for none.</summary>
    public Func<RecipeSpendFacts?>? Recipe { get; init; }

    /// <summary>Whether one of its errands needs a skill (<see cref="SkillCreditPlan.OrderOf"/>), or null for none.</summary>
    public Func<uint, bool>? Needed { get; init; }

    /// <summary>The level each skill was trained at.</summary>
    public Dictionary<uint, int> TrainedAt { get; } = [];

    /// <summary>Gains the levels up to <paramref name="level"/>, spending at each as the level up job does.</summary>
    public void To(int level)
    {
        for (var next = Qualities.Level + 1; next <= level; next++)
        {
            _server.LevelUp(next, (long)(Table.XpForLevel(next) - Table.XpForLevel(next - 1)), SkillCreditPlan.GrantedAt(Table, next));
            for (; _worn < Pieces(next) + _more; _worn++)
            {
                Wear(FirstPiece + (uint)_worn);
            }

            var spend = new LevelUpSpend(Table, SkillCreditPlan.OrderOf(Creation, Needed, H.State.Policy.Role), burdenTripPercent: null, H.R.Log, recipeFacts: Recipe, wieldFacts: Wield);
            spend.Begin(View);
            XpSpendRuleTests.Frames(H, _server, spend.Tick);
            Assert.True(spend.Done && spend.Failure is null, spend.Failure ?? "the spend did not end");
            foreach (var skill in spend.Trained)
            {
                TrainedAt[skill] = next;
            }

            if (_trips)
            {
                Learn();
            }
        }
    }

    /// <summary>Takes the first worn pieces from it, as a death leaves them on the corpse.</summary>
    public void Lose(int pieces)
    {
        for (var i = 0; i < pieces; i++)
        {
            H.R.Reducer.OnInventoryRemoveObject(H.R.Context, new InventoryRemoveObjectMsg(FirstPiece + (uint)i));
        }
    }

    private void Wear(uint guid)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: "Piece");
        H.R.Reducer.OnCreateObject(H.R.Context, basis with { Weenie = basis.Weenie with { ItemType = 0x2 } }, isUpdate: false);
        H.R.Reducer.OnWieldObject(H.R.Context, H.Header, new WieldObjectEvent(guid, 0x200));
    }

    private void Learn()
    {
        var ladder = LadderLoader.For(H.State);
        var rung = ladder.Rungs.FirstOrDefault(r => r.Band.Holds(Qualities.Level));
        if (rung is null || ScrivenerLearnPlan.PlayedGround(rung) is not { } key || GroundCatalog.TryGet(key) is not { } ground)
        {
            return;
        }

        foreach (var need in ladder.LearnNeeds(ground, rung, Qualities, H.State.Self.Spellbook, ScrivenerCatalog.Default, BuffBotCover.For(H.State).Covering, role: H.State.Policy.Role).Where(n => n.Kind == LearnNeedKind.Due).ToList())
        {
            H.State.Self.Spellbook.Learn(need.Spell!.SpellId);
        }
    }

    /// <summary>A skill as ACE's creation leaves it: five ranks when trained, ten points over its formula when specialised (Player_Skills.cs 171-232 @95ef426d).</summary>
    private static SkillDesc Created(uint id, uint advancementClass) => advancementClass switch
    {
        HeadlessCharacter.SpecializedSkill => new SkillDesc(id, 0, 1, advancementClass, 0, 10, 0, 0.0),
        HeadlessCharacter.TrainedSkill => new SkillDesc(id, 5, 1, advancementClass, 526, 0, 0, 0.0),
        _ => new SkillDesc(id, 0, 1, advancementClass, 0, 0, 0, 0.0),
    };
}

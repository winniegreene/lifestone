using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.State;
using Lifestone.Data.CharacterCreation;
using Lifestone.Net.Messages;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// Whether a character file's character can hold the items the file gives it (docs/character-file.md): the wield requirements of what it wears against its own sheet, and the slots of its main pack. The build asks it before
/// anything is sent, and the plan of a file and the growth of one ask it through the build's order (<see cref="DoraOrder"/>).
/// </summary>
public static class DoraItemCheck
{
    // PropertyInt 324, the one heritage a piece is made for (Player.CheckWieldRequirements, Player_Inventory.cs:2085-2103 @95ef426d).
    private const ushort HeritageSpecificArmor = 324;

    /// <summary>
    /// Throws an <see cref="ArgumentException"/> that names every item the character cannot hold, with what it asks and what the sheet has. Returns what the sheet does not answer, a named TODO each: a requirement on a value with the
    /// buffs in it, which the bare sheet misses and the spells of the other pieces may make up.
    /// </summary>
    /// <param name="sheet">The file's sheet, whose items stand in no buff but their own.</param>
    /// <param name="skills">The SkillTable, for the formula of any skill an item names.</param>
    public static IReadOnlyList<string> Check(DoraCopySheet sheet, SkillTableData skills)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(skills);
        var numbers = new SheetNumbers(DoraCopy.QualitiesOf(sheet), skills);
        var refused = new List<string>();
        var open = new List<string>();
        var worn = sheet.Items.Where(i => i.Place == CharacterItemPlace.Worn).ToList();
        foreach (var item in worn)
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"{item.Name} ({item.Wcid}), worn at 0x{item.Slot:X}");
            if (item.Int(HeritageSpecificArmor) is var heritage and not 0 && heritage != HeadlessCharacter.Heritage)
            {
                refused.Add(string.Create(CultureInfo.InvariantCulture, $"{name}: made for heritage {heritage}, and the build creates heritage {HeadlessCharacter.Heritage}"));
            }

            foreach (var asked in Appraised(item, item.Rows.Where(r => r.Kind == ItemRowKind.Int).Select(r => ((uint)r.Id, (int)r.Whole))).WieldRequirements)
            {
                // One requirement at a time: the judge stops at the first one unmet, and a later one may be a refusal where this one is open.
                var one = Appraised(item, [(AppraisalIds.WieldType, asked.Type), (AppraisalIds.WieldSkill, asked.Skill), (AppraisalIds.WieldDifficulty, asked.Difficulty)]);
                if (SelfEquipJudge.WieldUnmetNamed(one, numbers, out _) is not { } unmet)
                {
                    continue;
                }

                var what = asked.Type is 1 or 2 or 8 ? string.Create(CultureInfo.InvariantCulture, $" (skill {asked.Skill} is {DoraCopy.SkillName((uint)asked.Skill)})") : string.Empty;
                if (asked.Type is 1 or 3 or 5)
                {
                    open.Add($"TODO(dora-wield-buffed): {name}: {unmet}{what}; the sheet is read with no buff, and whether the spells of what is worn make up the rest is not worked out");
                }
                else
                {
                    refused.Add($"{name}: {unmet}{what}");
                }
            }
        }

        // The server mod builds a worn piece in the main pack, and she puts it on from there (ItemBuildVerb.cs TryPut): the last ones need a slot the loose items leave.
        var loose = sheet.Items.Count(i => i.Place == CharacterItemPlace.Main && !i.TakesPackSlot);
        var room = GearKit.PackCapacity - (worn.Count > 0 ? 1 : 0);
        if (loose > room)
        {
            refused.Add(string.Create(CultureInfo.InvariantCulture, $"the main pack: {loose} loose items, and it holds {room}{(worn.Count > 0 ? $" ({GearKit.PackCapacity} slots, one kept for the pieces to be worn, which are built in the pack)" : string.Empty)}"));
        }

        return refused.Count == 0
            ? open
            : throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"{sheet.Name} at level {sheet.Level} cannot hold the file's items: {string.Join("; ", refused)}"));
    }

    /// <summary>The item as the client's one wield rule takes it (<see cref="SelfEquipJudge.WieldUnmetNamed"/>): an appraisal of its PropertyInts.</summary>
    private static Appraisal Appraised(CharacterItem item, IEnumerable<(uint Id, int Value)> ints) => new(
        new IdentifyResponseMsg(
            item.Guid, IdentifyResponseFlags.IntStatsTable, true, ints.ToImmutableDictionary(i => i.Id, i => i.Value), ImmutableDictionary<uint, long>.Empty, ImmutableDictionary<uint, bool>.Empty,
            ImmutableDictionary<uint, double>.Empty, ImmutableDictionary<uint, string>.Empty, ImmutableDictionary<uint, uint>.Empty, [], null, null, null, null, null, null, null, null),
        0,
        0);

    /// <summary>The sheet's numbers for a wield requirement, each skill by the SkillTable's own formula. No buff stands on a sheet, so a current value is the base one.</summary>
    private sealed class SheetNumbers(PlayerQualities q, SkillTableData skills) : IGearSkills
    {
        // The skills ACE retired: a melee one is read as the highest of Light, Heavy and Finesse Weapons, a missile one as Missile Weapons (WorldObject.ConvertToMoASkill, WorldObject.cs:1025-1036; SkillExtensions, Skill.cs:72-89;
        // Player.GetHighestMeleeSkill, Player_Combat.cs:91-104 @95ef426d).
        private static readonly uint[] RetiredMissile = [2, 3, 8, 12];
        private const uint MissileWeapons = 47;

        private readonly QualitiesSkills _other = new(q);

        /// <inheritdoc/>
        public int Level => _other.Level;

        /// <inheritdoc/>
        public int? Base(uint skill) => Of(Now(skill));

        /// <inheritdoc/>
        public int? Current(uint skill) => Base(skill);

        /// <inheritdoc/>
        public int AdvancementClass(uint skill) => _other.AdvancementClass(Now(skill));

        /// <inheritdoc/>
        public int? Attribute(uint attribute) => _other.Attribute(attribute);

        /// <inheritdoc/>
        public int? VitalMax(uint vital) => _other.BaseVitalMax(vital);

        private int? Of(uint skill) => skills.TryGetSkill(skill, out var row) && SkillRules.TryBase(q, skill, row.Formula, row.MinLevel, out var value) ? (int)value : null;

        private uint Now(uint skill) => RetiredMissile.Contains(skill) ? MissileWeapons : SwingSheetLive.RetiredMelee.Contains(skill) ? SwingSheetLive.InTheirPlace.MaxBy(s => Of(s) ?? 0) : skill;
    }
}

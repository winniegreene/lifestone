namespace Lifestone.Client.Session.Mage;

/// <summary>
/// What an Oil of Rendering makes of a training weapon, by the world database's recipe (ace_world.recipe joined to cook_book, source 12711): no skill, no difficulty, the oil and the weapon destroyed on success. A role names its targets in
/// their order (<see cref="CharacterRole.OilCrafts"/>).
/// </summary>
/// <param name="Target">The weenie class of the weapon the oil is used on.</param>
/// <param name="TargetName">Its name.</param>
/// <param name="Made">The weenie class it becomes (<c>success_W_C_I_D</c>).</param>
/// <param name="MadeName">Its name.</param>
/// <param name="Recipe">The recipe's id.</param>
/// <param name="Gives">What the made item has over the target, for the log.</param>
/// <param name="Next">What picks it up afterwards, for the log.</param>
public sealed record OilCraft(uint Target, string TargetName, uint Made, string MadeName, uint Recipe, string Gives, string Next)
{
    /// <summary>The Oil of Rendering (class oilacademy): the Academy's Jonathan (29324) gives two.</summary>
    public const uint OilWcid = 12711;

    /// <summary>
    /// The Training Wand made an Academy Wand. It carries Focus Other I, Willpower Other I and Mana Conversion Mastery Other I (each +10; ace_world.weenie_properties_spell_book and spell.stat_Mod_Val), 400 item mana (PropertyInt 107,
    /// 108), ItemDifficulty 15 (109), Bonded and IsSellable 0; the Training Wand carries no spell.
    /// </summary>
    public static OilCraft Wand { get; } = new(12748, "Training Wand", 12759, "Academy Wand", 2470, "Focus, Willpower and Mana Conversion Mastery I, 400 mana", "the caster pick next wields the best caster held");

    /// <summary>
    /// The Training Dirk made an Academy Dirk: Damage 18 for 10, WeaponTime 15 for 25, WeaponOffense and WeaponDefense 1.03 for 1, Bonded, IsSellable 0, with the variance 0.5 and the burden 50 of the Training Dirk (ace_world.weenie_properties_int
    /// 44, 49, 33, 5, weenie_properties_float 62, 29, 22 and weenie_properties_bool 69).
    /// </summary>
    public static OilCraft Dirk { get; } = new(12739, "Training Dirk", 12750, "Academy Dirk", 2465, "damage 18 for 10, weapon time 15 for 25, 3% more to hit and to parry", "the hands' rule next picks the weapon");
}

using Lifestone.Client.RetailUi.CharacterCreation;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Data.Appearance;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Play;

/// <summary>
/// The stand-in's barber over the user's dats (<see cref="IStandInBarber"/>; docs/retail-ui.md section 23.22): the stand-in player's appearance is its CharGen look
/// (<see cref="OfflinePlayerLook"/>) as ACE's StartBarber would write it (<see cref="StartIdsOf"/>), a FinishBarber is checked as ACE checks it (<see cref="StandInBarberCheck"/>), and an accepted one
/// becomes the player's look, composed as character creation composes it, the garments kept. The host makes the dresser that draws a look.
/// </summary>
public sealed class StandInDatBarber : IStandInBarber
{
    private readonly Cg3DViewData _data;
    private readonly CharGenGender _sex;
    private readonly Func<ObjDesc, IStandInDresser> _dresser;
    private CharGenLook _look;

    /// <summary>A barber for the player of <paramref name="look"/>.</summary>
    /// <param name="data">The CharGen record and the PalSets.</param>
    /// <param name="catalog">The CharGen data.</param>
    /// <param name="look">The player's look now.</param>
    /// <param name="dresser">Makes the dresser of a base look (the host's: it applies the worn pieces).</param>
    /// <exception cref="InvalidDataException">The look's heritage or gender is not in the CharGen data.</exception>
    public StandInDatBarber(Cg3DViewData data, CharGenCatalog catalog, CharGenLook look, Func<ObjDesc, IStandInDresser> dresser)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(dresser);
        _data = data;
        _dresser = dresser;
        _look = look;
        _sex = catalog.Data.TryGetHeritage((uint)look.Heritage, out var hg) && hg.TryGetGender((uint)look.Sex, out var sex)
            ? sex
            : throw new InvalidDataException($"TODO(barber-standin-hook): CharGen has no heritage {look.Heritage} gender {look.Sex}");
    }

    /// <inheritdoc/>
    public uint Heritage => (uint)_look.Heritage;

    /// <inheritdoc/>
    public uint Gender => (uint)_look.Sex;

    /// <summary>The player's look now.</summary>
    public CharGenLook Look => _look;

    /// <inheritdoc/>
    public BarberIds Current => StartIdsOf(_look);

    /// <summary>The words retail's Apply sends for <paramref name="look"/>, with the option unchecked and the style's Setup.</summary>
    /// <exception cref="InvalidDataException">The look's ids cannot be made.</exception>
    public BarberIds IdsOf(in CharGenLook look) =>
        BarberRules.Compose(_sex, Heritage, look, Setup(look.HairStyle), false, PalSet, out var ids, out _)
            ? ids
            : throw new InvalidDataException("TODO(barber-standin-hook): the stand-in player's look gives no appearance ids");

    /// <summary>
    /// The words ACE's StartBarber writes for a player of <paramref name="look"/> (<c>GameEventStartBarber</c>), with the ids as character creation stored them
    /// (<c>PlayerFactory.cs</c> 83-88): the head object only for a style of one part change (<c>SexCG.GetHeadObject</c>), so 0 for the Gear Knights and the Olthoi, and
    /// the hair texture from the style's texture change #0 whenever it has one (<c>SexCG.GetHairTexture</c>), whatever the heritage. The rest are retail's
    /// (<see cref="IdsOf"/>), as character creation sent them.
    /// </summary>
    /// <exception cref="InvalidDataException">The look's ids cannot be made.</exception>
    public BarberIds StartIdsOf(in CharGenLook look)
    {
        var ids = IdsOf(look);
        var style = _sex.HairStyles[look.HairStyle];
        var parts = style.ObjDesc.AnimPartChanges;
        var textures = style.ObjDesc.TextureChanges;
        return ids with
        {
            HeadObject = parts.Count == 1 ? parts[0].PartId : 0,
            HeadTexture = textures.Count > 0 ? textures[0].NewTexture : 0,
            DefaultHeadTexture = textures.Count > 0 ? textures[0].OldTexture : 0,
        };
    }

    /// <inheritdoc/>
    public StandInBarberRefusal? Refusal(in BarberIds requested) => StandInBarberCheck.Refusal(Heritage, _sex, requested, PalSet);

    /// <inheritdoc/>
    public IStandInDresser Restyle(in BarberIds requested)
    {
        _look = LookOf(requested);
        var composition = CharGenAppearance.Compose(_data.Record, _look, _data.Dats);
        return _dresser(composition.ObjDesc);
    }

    /// <summary>The look <paramref name="ids"/> come back to through retail's lookups, the garments kept from the current look.</summary>
    public CharGenLook LookOf(in BarberIds ids)
    {
        var second = BarberRules.IsSkeleton(ids.SetupId);
        var bald = ids.HeadTexture == CharGenAppearanceIds.BaldTexture;
        var (hairColor, hairShade) = CharGenAppearanceIds.HairColorFromId(_sex, ids.HairPalette, PalSet);
        return _look with
        {
            HairStyle = CharGenAppearanceIds.HairIndexFromId(_sex, ids.HeadObject, bald),
            EyeStrip = CharGenAppearanceIds.EyeStripIndexFromId(_sex, ids.EyesTexture, second, bald),
            NoseStrip = CharGenAppearanceIds.NoseStripIndexFromId(_sex, ids.NoseTexture, second),
            MouthStrip = CharGenAppearanceIds.MouthStripIndexFromId(_sex, ids.MouthTexture, second),
            HairColor = hairColor,
            HairShade = hairShade,
            SkinShade = Math.Min(1.0, CharGenAppearanceIds.SkinShadeFromId(_sex, ids.SkinPalette, PalSet)),
            EyeColor = CharGenAppearanceIds.EyeColorFromId(_sex, ids.EyesPalette),
        };
    }

    private uint Setup(int hairStyle) =>
        hairStyle >= 0 && hairStyle < _sex.HairStyles.Count && _sex.HairStyles[hairStyle].AlternateSetup != 0 ? _sex.HairStyles[hairStyle].AlternateSetup : _sex.SetupId;

    private IReadOnlyList<uint>? PalSet(uint id) => _data.Dats.GetPalSet(id) is { } set ? [.. set.Palettes.Select(static p => (uint)p)] : null;
}

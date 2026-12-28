using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>A second weapon, in his pack, and the server's side of the exchange with the one in his hand (Player_Inventory.cs <c>HandleActionPutItemInContainer</c> and <c>HandleActionGetAndWieldItem</c> @95ef426d).</summary>
internal sealed partial class HuntScriptRig
{
    public const uint SpareGuid = 0x80007777;

    private const double HandSeconds = 0.5;
    private AppraisalWeaponProfile? _spareShows;

    /// <summary>The weapon that was in his hand when the other came into his pack.</summary>
    public uint FirstWeapon { get; private set; }

    /// <summary>The exchanges the server was asked for, in order.</summary>
    public IReadOnlyList<(uint Type, uint Item)> HandSends => [.. Sends.Where(s => s.Type is GameActionTypes.GetAndWieldItem or GameActionTypes.PutItemInContainer).Select(s => (s.Type, s.First))];

    /// <summary>Puts a weapon into his pack and tells him its figures, as an appraisal before the fight did.</summary>
    public void SpareWeapon(string name, uint wcid, AppraisalWeaponProfile shows)
    {
        (_spareShows, FirstWeapon) = (shows, Fighter.At(EquipMask.MeleeWeapon).Single().Guid);
        Put(SpareGuid);
        var made = PackObject(SpareGuid, new Wares(wcid, name, 0x1, 200, 50), 1);
        Sink.OnCreateObject(Ctx, made with { Weenie = made.Weenie with { Header = made.Weenie.Header | WeenieHeaderFlags.ValidLocations, ValidLocations = (uint)EquipMask.MeleeWeapon } }, isUpdate: false);
        Identify(SpareGuid);
    }

    private AppraisalWeaponProfile? WeaponOf(uint guid) => guid == SpareGuid ? _spareShows : guid == FirstWeapon || InHisHand(guid) ? WeaponShows : null;

    /// <summary>True when the action moves one of the two weapons.</summary>
    private bool Exchange(uint type, uint item, uint where)
    {
        if (_spareShows is null || WeaponOf(item) is null)
        {
            return false;
        }

        At(HandSeconds, () =>
        {
            if (type == GameActionTypes.GetAndWieldItem)
            {
                Sink.OnWieldObject(Ctx, Header(GameEventTypes.WieldObject), new WieldObjectEvent(item, where));
            }
            else
            {
                Put(item);
            }
        });
        return true;
    }
}

using System.Buffers.Binary;
using Lifestone.Data.Dat;

namespace Lifestone.Data.Ui;

/// <summary>
/// The gameplay options' names, tooltips and defaults as the option pages read them (docs/retail-ui.md section 21.8): the DBPropertyCollection at enum group 2, value 21 holds property 0xD2, a list of
/// option structs (each: 0xD4 the name and 0xD5 the tooltip as string references, 0xD6 the option's property id; <c>UIOption::InqGameplayOptionProperty</c>, 11.6096 0x004F0160, and
/// <c>InqGameplayOptionNameAndTooltip</c>, 0x004F03E0), and the collection at enum group 2, value 22 the defaults by property id (<c>UIOption::InqDefaultGameplayOptionProperty</c>, 0x004F0560).
/// </summary>
/// <remarks>
/// The bytes are read as the dats hold them: a collection is its DID then a struct; a struct is a bucket byte, a count byte and that many entries of a key and a property; a property is its id and its
/// value, sized by the master property table's type. Only the shapes these two collections hold are decoded (bool, integer, float, enum, data id, bitfield 32 and 64, string reference, array,
/// struct); any other is a loud failure (<c>TODO(retailui-option-info)</c>), never a guess.
/// </remarks>
public sealed class GameplayOptionInfo
{
    /// <summary>The enum group of the option collections.</summary>
    public static readonly EnumGroup CollectionGroup = new(2);

    /// <summary>The names-and-tooltips collection's enum.</summary>
    public const uint NamesEnum = 21;

    /// <summary>The defaults collection's enum.</summary>
    public const uint DefaultsEnum = 22;

    private const uint ListProperty = 0xD2, NameMember = 0xD4, TooltipMember = 0xD5, OptionMember = 0xD6;

    private readonly Dictionary<uint, (UiStringRef Name, UiStringRef Tooltip)> _names = [];
    private readonly Dictionary<uint, UiProperty> _defaults = [];

    private GameplayOptionInfo()
    {
    }

    /// <summary>The options the names collection describes, by property id.</summary>
    public IReadOnlyCollection<uint> Described => _names.Keys;

    /// <summary>Reads both collections from <paramref name="dats"/> (a missing collection leaves its part empty).</summary>
    /// <exception cref="InvalidDataException">A collection holds a shape this reader does not decode.</exception>
    public static GameplayOptionInfo Load(DatSet dats)
    {
        ArgumentNullException.ThrowIfNull(dats);
        var table = MasterPropertyTable.Load(dats);
        byte[]? Bytes(uint value) => dats.EnumMaps.TryResolve(CollectionGroup, value, out var did) ? dats.TryGetPortalBytes(did) : null;
        return Parse(Bytes(NamesEnum), Bytes(DefaultsEnum), id => table.TryGet(id, out var p) ? p.Type : null);
    }

    /// <summary>Reads the two collections' bytes with the property types <paramref name="typeOf"/> gives (tests pass synthetic ones).</summary>
    public static GameplayOptionInfo Parse(byte[]? names, byte[]? defaults, Func<uint, UiPropertyType?> typeOf)
    {
        ArgumentNullException.ThrowIfNull(typeOf);
        var info = new GameplayOptionInfo();
        if (names is not null)
        {
            var reader = new Reader(names, typeOf);
            reader.UInt32();
            foreach (var (_, property) in reader.Struct())
            {
                if (property is not UiArrayProperty { Id: ListProperty } list)
                {
                    continue;
                }

                foreach (var element in list.Items)
                {
                    if (element is not UiStructProperty option)
                    {
                        continue;
                    }

                    UiStringRef? name = null, tooltip = null;
                    uint? id = null;
                    foreach (var member in option.Members.Values)
                    {
                        switch (member)
                        {
                            case UiStringInfoProperty { Id: NameMember } s:
                                name = s.Value;
                                break;
                            case UiStringInfoProperty { Id: TooltipMember } s:
                                tooltip = s.Value;
                                break;
                            case UiEnumProperty { Id: OptionMember } e:
                                id = e.Value;
                                break;
                        }
                    }

                    if (id is { } option1 && name is { } n)
                    {
                        info._names[option1] = (n, tooltip ?? default);
                    }
                }
            }
        }

        if (defaults is not null)
        {
            var reader = new Reader(defaults, typeOf);
            reader.UInt32();
            foreach (var (_, property) in reader.Struct())
            {
                info._defaults[property.Id] = property;
            }
        }

        return info;
    }

    /// <summary><c>UIOption::InqGameplayOptionNameAndTooltip</c>: the option's name and tooltip; false when the names collection does not describe it.</summary>
    public bool TryGetNameAndTooltip(uint propertyId, out UiStringRef name, out UiStringRef tooltip)
    {
        if (_names.TryGetValue(propertyId, out var entry))
        {
            (name, tooltip) = entry;
            return true;
        }

        name = tooltip = default;
        return false;
    }

    /// <summary><c>UIOption::InqDefaultGameplayOptionProperty</c>: the option's default; false when the defaults collection lacks it.</summary>
    public bool TryGetDefault(uint propertyId, out UiProperty? value) => _defaults.TryGetValue(propertyId, out value);

    private sealed class Reader(byte[] bytes, Func<uint, UiPropertyType?> typeOf)
    {
        private int _at;

        public uint UInt32()
        {
            Need(4);
            var v = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(_at));
            _at += 4;
            return v;
        }

        public byte Byte()
        {
            Need(1);
            return bytes[_at++];
        }

        public List<(uint Key, UiProperty Property)> Struct()
        {
            Byte(); // the hash table's bucket byte
            var count = Byte();
            var entries = new List<(uint, UiProperty)>(count);
            for (var i = 0; i < count; i++)
            {
                var key = UInt32();
                entries.Add((key, Property()));
            }

            return entries;
        }

        private UiProperty Property()
        {
            var id = UInt32();
            var type = typeOf(id) ?? throw Bad($"property 0x{id:X8} is not in the master property table");
            switch (type)
            {
                case UiPropertyType.Bool:
                    return new UiBoolProperty(id, Byte() != 0);
                case UiPropertyType.PropertyName:
                    return new UiEnumProperty(id, UInt32()); // a property id (0xD6 names the option's property); kept as its 32-bit value
                case UiPropertyType.Integer:
                    return new UiIntegerProperty(id, unchecked((int)UInt32()));
                case UiPropertyType.Float:
                    return new UiFloatProperty(id, BitConverter.Int32BitsToSingle(unchecked((int)UInt32())));
                case UiPropertyType.Enum:
                    return new UiEnumProperty(id, UInt32());
                case UiPropertyType.DataId:
                    return new UiDataIdProperty(id, UInt32());
                case UiPropertyType.Bitfield32:
                    return new UiBitfield32Property(id, UInt32());
                case UiPropertyType.Bitfield64:
                    var low = UInt32();
                    var high = UInt32();
                    return new UiBitfield64Property(id, ((ulong)high << 32) | low);
                case UiPropertyType.StringInfo:
                    // StringInfo::Serialize's shape in 0xD4 and 0xD5: the override byte 0 (no literal), the string id, the table id, has-strings 0, the variables' bucket byte, count 0.
                    if (Byte() != 0)
                    {
                        throw Bad($"string property 0x{id:X8} holds a literal or another shape");
                    }

                    var stringId = UInt32();
                    var tableId = UInt32();
                    if (Byte() != 0)
                    {
                        throw Bad($"string property 0x{id:X8} carries its strings");
                    }

                    Byte();
                    if (Byte() != 0)
                    {
                        throw Bad($"string property 0x{id:X8} has variables");
                    }

                    return new UiStringInfoProperty(id, new UiStringRef(stringId, tableId));
                case UiPropertyType.Array:
                    var n = UInt32();
                    var values = new List<UiProperty>((int)Math.Min(n, 1024));
                    for (var i = 0u; i < n; i++)
                    {
                        values.Add(Property());
                    }

                    return new UiArrayProperty(id, values);
                case UiPropertyType.Struct:
                    return new UiStructProperty(id, Struct().ToDictionary(static e => e.Key, static e => e.Property));
                default:
                    throw Bad($"property 0x{id:X8} is of type {type}, which this reader does not decode");
            }
        }

        private void Need(int count)
        {
            if (_at + count > bytes.Length)
            {
                throw Bad("the collection ends early");
            }
        }

        private InvalidDataException Bad(string what) => new($"TODO(retailui-option-info): gameplay option collection at byte {_at}: {what}");
    }
}

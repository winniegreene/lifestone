using Lifestone.Data.Ui;

namespace Lifestone.Data.Tests.Ui;

/// <summary>Retail's key map file (docs/retail-ui.md section 21.8.2): the round trip of the dat defaults, the fields, and the all-or-nothing rejection.</summary>
public sealed class RetailKeymapFileTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private (RetailMasterInputMap Map, DatKeymapNames Names, RetailActionMap Actions) Defaults()
    {
        var actions = RetailActionMap.Load(fixture.Dats);
        var map = RetailMasterInputMap.Defaults(RetailKeyMap.Load(fixture.Dats), RetailKeyMap.Load(fixture.Dats, 1), Conflicts(actions));
        return (map, new DatKeymapNames(new Lifestone.Data.Dat.EnumMapperNames(fixture.Dats)), actions);
    }

    private static Func<uint, IReadOnlyList<uint>> Conflicts(RetailActionMap actions) => m => actions.ConflictingInputMaps.TryGetValue(m, out var list) ? list : [];

    [Fact]
    public void Retail_knows_248_semantic_names_and_every_name_reads_back_its_semantic()
    {
        Assert.Equal(248, DirectInputNames.Count); // ControlNameMapper::LoadSemantics registers 248
        foreach (var type in new[] { RetailDeviceType.Keyboard, RetailDeviceType.Mouse, RetailDeviceType.Joystick })
        {
            foreach (var (name, semantic) in DirectInputNames.NamesOf(type))
            {
                Assert.True(DirectInputNames.TryGetSemantic(type, name, out var back));
                Assert.Equal(semantic, back);
                Assert.NotNull(DirectInputNames.NameOf(type, semantic));
            }
        }

        // The written name is the first in ControlNameMapper's 23-bucket hash order (GetNameBySemantic 11.6096 0x0068B800), not the first registered.
        Assert.Equal("DIK_BACK", DirectInputNames.NameOf(RetailDeviceType.Keyboard, 0x0E));
        Assert.Equal("DIK_UPARROW", DirectInputNames.NameOf(RetailDeviceType.Keyboard, 0xC8));
        Assert.Equal("DIK_PGUP", DirectInputNames.NameOf(RetailDeviceType.Keyboard, 0xC9));
        Assert.Equal("DIMOFS_Z", DirectInputNames.NameOf(RetailDeviceType.Mouse, 8));
        Assert.Equal("DIMOFS_BUTTON1", DirectInputNames.NameOf(RetailDeviceType.Mouse, 0x0D));
        Assert.Equal(0x452u, DirectInputNames.StringHash("AB")); // compute_str_hash: 'A' * 16 + 'B' = 0x410 + 0x42
    }

    [Fact]
    public void Meta_modes_are_written_bit_reversed()
    {
        Assert.Equal(3u, RetailKeymapFile.ReverseBits(0xC0000000)); // Shift + Ctrl, the help text's example
        Assert.Equal(0x80000000u, RetailKeymapFile.ReverseBits(1));
    }

    [RequiresLocalDatsFact]
    public void The_dat_defaults_round_trip_through_the_text()
    {
        var (map, names, actions) = Defaults();
        var text = RetailKeymapFile.Format(map, names, "line one\nline two");
        var read = RetailKeymapFile.Parse(text, names, actions, Conflicts(actions));
        Assert.Empty(read.Problems);
        Assert.NotNull(read.Map);
        Assert.True(read.Map.ContentEquals(map));
        Assert.Equal(map.Name, read.Map.Name);
        Assert.StartsWith("#line one\n#line two\n" + map.Name + " [ ", text, StringComparison.Ordinal); // InsertComments: '#' and the text, no space
        Assert.Contains("\n\nDevices [ Keyboard [ GUID_SysKeyboard ] Mouse [ GUID_SysMouse ] ]\n", text, StringComparison.Ordinal); // a blank line before each top-level node
        Assert.Contains("\n\nBindings\n[\n  ", text, StringComparison.Ordinal); // a tree deeper than 3 levels wraps: '[' on its own line, two spaces a level
        Assert.DoesNotContain("\t", text, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void A_binding_writes_its_meta_keys_reversed_and_its_activation_only_when_not_click()
    {
        var (_, names, actions) = Defaults();
        var map = new RetailMasterInputMap(Conflicts(actions));
        map.AddDevice(new RetailDevice(RetailDeviceType.Keyboard, RetailKeymapFile.SysKeyboard));
        map.AddDevice(new RetailDevice(RetailDeviceType.Mouse, RetailKeymapFile.SysMouse));
        map.AddMetaKey(new RetailMetaKey(new RetailControl(0x2Au << 16), 0x80000000));
        map.AddMetaKey(new RetailMetaKey(new RetailControl(0x1Du << 16), 0x40000000));
        var forward = actions.Actions.First(a => a.InputMapId == 4 && a.IsUserBindable && a.Toggle is not (RetailToggleType.AutoRepeat or RetailToggleType.Continuous));
        map.AddMapping(4, forward.ActionId, new RetailQualifiedControl(new RetailControl(0x32u << 16), 0xC0000000, 3));
        map.AddMapping(4, forward.ActionId, new RetailQualifiedControl(new RetailControl(0x33u << 16), 0, 3));
        map.AddMapping(4, forward.ActionId, new RetailQualifiedControl(new RetailControl((0x0Du << 16) | 1), 0, 0x60));
        var text = RetailKeymapFile.Format(map, names, null);
        var action = names.ActionName(forward.ActionId);
        Assert.Contains($"{action} [ 0 DIK_M 0x00000003 ]", text, StringComparison.Ordinal);
        Assert.Contains($"{action} [ 0 DIK_COMMA ]", text, StringComparison.Ordinal);
        Assert.Contains($"{action} [ 1 DIMOFS_BUTTON1 0x00000000 MouseDblClick ]", text, StringComparison.Ordinal);
        Assert.Contains("MetaKeys [ 1 [ 0 DIK_LSHIFT ] 2 [ 0 DIK_LCONTROL ] ]", text, StringComparison.Ordinal);
        Assert.True(RetailKeymapFile.Parse(text, names, actions, null).Map!.ContentEquals(map));
    }

    [RequiresLocalDatsFact]
    public void One_bad_line_rejects_the_whole_file_with_every_problem_listed()
    {
        var (map, names, actions) = Defaults();
        var text = RetailKeymapFile.Format(map, names, null);
        var someAction = names.ActionName(map.BindingsOf(4)[0].Action)!;
        var broken = text.Replace($"{someAction} [ 0 ", "NoSuchAction [ 0 ", StringComparison.Ordinal).Replace("DIK_W ]", "DIK_NOPE ]", StringComparison.Ordinal);
        var read = RetailKeymapFile.Parse(broken, names, actions, null);
        Assert.Null(read.Map);
        Assert.Contains(read.Problems, p => p.Contains("unknown action name NoSuchAction", StringComparison.Ordinal));
        Assert.Contains(read.Problems, p => p.Contains("invalid control specification", StringComparison.Ordinal));

        // An action not allowed in the input map it is listed under: move a movement action's line into the chat map.
        var notAllowed = text.Replace("Bindings\n[", "Bindings\n[ " + names.InputMapName(0x1000000A) + " [ " + someAction + " [ 0 DIK_Q ] ]", StringComparison.Ordinal);
        Assert.Contains(RetailKeymapFile.Parse(notAllowed, names, actions, null).Problems, p => p.Contains("not allowed in its input map", StringComparison.Ordinal));
        Assert.NotEmpty(RetailKeymapFile.Parse("gmDefaultMap [ GUID_SysKeyboard", names, actions, null).Problems);
        Assert.NotEmpty(RetailKeymapFile.Parse(string.Empty, names, actions, null).Problems);
    }

    [RequiresLocalDatsFact]
    public void Names_are_quoted_and_escaped_as_retail_writes_them_and_read_back()
    {
        var (_, names, actions) = Defaults();
        var map = new RetailMasterInputMap(Conflicts(actions), "my \"map\" (1)", new Guid("01234567-89AB-CDEF-0123-456789ABCDEF"));
        map.AddDevice(new RetailDevice(RetailDeviceType.Keyboard, RetailKeymapFile.SysKeyboard));
        map.AddDevice(new RetailDevice(RetailDeviceType.Mouse, RetailKeymapFile.SysMouse));
        map.AddDevice(new RetailDevice(RetailDeviceType.Virtual, RetailKeymapFile.Virtual));
        var text = RetailKeymapFile.Format(map, names, "first\n\nlast\n");

        // InsertComments keeps the blank line; PutQuotedString quotes a name with a space or a parenthesis and puts a backslash before a quote; Turbine_GUID::ToString has no braces.
        Assert.StartsWith("#first\n#\n#last\n\"my \\\"map\\\" (1)\" [ 01234567-89AB-CDEF-0123-456789ABCDEF ]\n", text, StringComparison.Ordinal);
        Assert.Contains("Virtual [ GUID_Virtual ]", text, StringComparison.Ordinal);
        var read = RetailKeymapFile.Parse(text, names, actions, null);
        Assert.Empty(read.Problems);
        Assert.Equal(map.Name, read.Map!.Name);
        Assert.Equal(map.Guid, read.Map.Guid);
        Assert.Equal(RetailKeymapFile.Virtual, read.Map.Devices[2].Guid);
        Assert.Contains(RetailKeymapFile.Parse(text.Replace("[ 01234567-", "[ \"{01234567-", StringComparison.Ordinal).Replace("CDEF ]", "CDEF}\" ]", StringComparison.Ordinal), names, actions, null).Problems,
            p => p.Contains("GUID", StringComparison.Ordinal)); // a braced GUID is not Turbine_GUID::Convert's form
    }
}

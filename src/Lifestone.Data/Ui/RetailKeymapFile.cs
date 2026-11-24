using System.Globalization;
using System.Text;
using Lifestone.Data.Dat;

namespace Lifestone.Data.Ui;

/// <summary>The enum names a key map file uses for input maps and actions (retail's <c>FileNodeUtils::SetNameAsEnum</c> with the enum groups 0x1A and 0x19).</summary>
public interface IRetailKeymapNames
{
    /// <summary>The name of input map <paramref name="inputMapId"/>, or null.</summary>
    string? InputMapName(uint inputMapId);

    /// <summary>The input map named <paramref name="name"/>.</summary>
    bool TryInputMap(string name, out uint inputMapId);

    /// <summary>The name of action <paramref name="actionId"/>, or null.</summary>
    string? ActionName(uint actionId);

    /// <summary>The action named <paramref name="name"/>.</summary>
    bool TryAction(string name, out uint actionId);
}

/// <summary>The names from the dats' EnumMappers (<c>EnumMapper::GetString</c>): input maps are map 0x1A, actions map 0x19 (the map ids <c>CInputMap::ToFileNode</c> passes).</summary>
/// <param name="names">The dats' EnumMapper names.</param>
public sealed class DatKeymapNames(EnumMapperNames names) : IRetailKeymapNames
{
    /// <summary>The EnumMapper of input map names.</summary>
    public const uint InputMapMapper = 0x1A;

    /// <summary>The EnumMapper of action names.</summary>
    public const uint ActionMapper = 0x19;

    /// <inheritdoc/>
    public string? InputMapName(uint inputMapId) => names.GetString(InputMapMapper, inputMapId);

    /// <inheritdoc/>
    public bool TryInputMap(string name, out uint inputMapId) => names.TryFindValue(InputMapMapper, name, out inputMapId);

    /// <inheritdoc/>
    public string? ActionName(uint actionId) => names.GetString(ActionMapper, actionId);

    /// <inheritdoc/>
    public bool TryAction(string name, out uint actionId) => names.TryFindValue(ActionMapper, name, out actionId);
}

/// <summary>What reading a key map file gave: the map, or none and every problem (retail rejects the whole file on any error).</summary>
/// <param name="Map">The map read, or null when the file was rejected.</param>
/// <param name="Problems">Each problem, with its line.</param>
public sealed record RetailKeymapReadResult(RetailMasterInputMap? Map, IReadOnlyList<string> Problems);

/// <summary>
/// Retail's key map file (<c>acclient.keymap</c>; docs/retail-ui.md section 21.8.2): the text tree <c>CMasterInputMap::ToFileNode</c> (11.6096 0x0068E850) writes and
/// <c>FromFileNode</c> (0x00690F30) reads, through <c>PFileParser</c> (<c>SaveToFile</c> 0x006BB740, <c>LoadFromFile</c> 0x006BB3D0).
/// </summary>
/// <remarks>
/// <para>
/// The tree: the map's name node (the help comment <c>ID_KeymapHelp</c> before it, its GUID under it); <c>Devices [ &lt;type&gt; [ &lt;GUID&gt; ] ... ]</c>; <c>MetaKeys [ &lt;n&gt; [ &lt;control&gt; ] ... ]</c>
/// with n = 32 minus the index of the meta mode's lowest set bit (Shift 1, Ctrl 2); <c>Bindings [ &lt;input map&gt; [ &lt;action&gt; [ &lt;control&gt; [meta] [activation] ] ... ] ... ]</c> where a control
/// is its device index, its semantic's name (<see cref="DirectInputNames"/>) and its sub-control's name when it has one (<c>ControlSpecification::ToFileNode</c> 0x0068BB80), the
/// meta mode is written bit-reversed in hex (<c>BitUtils::ReverseBits</c> 0x0068D710: Ctrl+Shift is 0x00000003) when it is not 0 or the activation is not Click, and the activation's name
/// only when it is not Click (<c>CInputMap::ToFileNode</c> 0x0068E1F0).
/// </para>
/// <para>
/// <b>Syntax</b> (<c>PFileParser</c>, re-expressed in <c>Writer</c>): a node is a name and, when it has sub-nodes, <c>[ sub-nodes ]</c>. A name is put in double quotes when it is
/// empty or holds a tab, a space, <c>#</c>, <c>(</c>, <c>)</c>, a comma, a bracket or a brace, and a backslash goes before a line feed, a carriage return, a quote or a backslash
/// (<c>PutQuotedString</c> 0x006BAE50). A node wraps, putting <c>[</c>, each sub-node and <c>]</c> on lines of their own indented by two spaces a level (the <c>indent_string</c>), when
/// <c>CheckWrapTree</c> (0x006BABF0) over 80 characters and 3 levels passes 80 (<c>FormatNode</c> 0x006BB5C0); a blank line goes before every top-level node, before a wrapped node that is
/// not the first of its level and after a wrapped node. A comment is <c>#</c> and its text with no space, one <c>#</c> a line, blank and trailing lines kept (<c>InsertComments</c>
/// 0x006BB420). A GUID is <c>GUID_SysKeyboard</c>, <c>GUID_SysMouse</c>, <c>GUID_Virtual</c> or the form <c>Turbine_GUID::ToString</c> writes (<c>WriteGuidToFileNode</c> 0x0068DFD0,
/// <c>ReadGuidFromFileNode</c> 0x0068DDB0). The reader (<c>NewParser::ParseNodeName</c> 0x006BC110) splits names on white space and commas, ends a bare name at a quote, <c>#</c>, a parenthesis, a bracket or a
/// brace, and takes a backslash's next character as it is.
/// </para>
/// <para>
/// <b>All or nothing</b> (<c>CMasterInputMap::FromFileNode</c> 0x00690F30, <c>ReadBindingsFromFileNode</c> 0x006909E0, <c>CInputMap::FromFileNode</c> 0x00690300): any error rejects the
/// whole file: a missing section, a bad GUID or device, an invalid or repeated input map name, an unknown action name, an invalid control, meta flags or activation, an activation the
/// action's toggle type does not allow (<c>CInputMap::VerifyActivationAndToggleType</c> 0x0068DCB0: types 4 and 5 need a bit of 0xA9), or an action not allowed in its input map
/// (<c>ActionMap::IsActionAllowedInInputMap</c> 0x00686470; action 1, the placeholder, is allowed everywhere).
/// </para>
/// </remarks>
public static class RetailKeymapFile
{
    /// <summary>DirectInput's <c>GUID_SysKeyboard</c> (dinput.h).</summary>
    public static readonly Guid SysKeyboard = new("6F1D2B61-D5A0-11CF-BFC7-444553540000");

    /// <summary>DirectInput's <c>GUID_SysMouse</c> (dinput.h).</summary>
    public static readonly Guid SysMouse = new("6F1D2B60-D5A0-11CF-BFC7-444553540000");

    /// <summary>Turbine's <c>GUID_Virtual</c> (the 11.4186 data symbol <c>GUID_Virtual_0</c>, compared by <c>CMasterInputMap::WriteGuidToFileNode</c> 11.6096 0x0068DFD0).</summary>
    public static readonly Guid Virtual = new("C8854010-4D36-445B-85ED-5DA62CBA27E4");

    private const int WrapWidth = 80;
    private const int WrapDepth = 3;
    private const string Indent = "  ";

    private static readonly string[] SubControlNames = ["None", "AxisPositive", "AxisNegative", "POVUp", "POVRight", "POVDown", "POVLeft"];

    private static readonly (uint Activation, string Name)[] ActivationNames =
    [
        (1, "Down"), (2, "Up"), (3, "Click"), (4, "Tap"), (8, "DblClickDown"), (0x10, "DblClickUp"), (0x18, "DblClick"), (0x20, "NearbyDown"), (0x40, "NearbyUp"),
        (0x60, "MouseDblClick"), (0x80, "Analog"),
    ];

    private static readonly (RetailDeviceType Type, string Name)[] DeviceNames =
    [
        (RetailDeviceType.Keyboard, "Keyboard"), (RetailDeviceType.Mouse, "Mouse"), (RetailDeviceType.Joystick, "Joystick"), (RetailDeviceType.Virtual, "Virtual"),
    ];

    /// <summary>Writes <paramref name="map"/> as retail's text, with <paramref name="helpComment"/> (the <c>ID_KeymapHelp</c> text) before it. Bindings whose names are unknown are left out.</summary>
    public static string Format(RetailMasterInputMap map, IRetailKeymapNames names, string? helpComment)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(names);
        var root = new Node(map.Name);
        root.Children.Add(GuidNode(map.Guid));
        root.Comment = helpComment ?? string.Empty;

        var devices = new Node("Devices");
        foreach (var device in map.Devices)
        {
            var node = new Node(NameOfDevice(device.Type));
            node.Children.Add(GuidNode(device.Guid));
            devices.Children.Add(node);
        }

        var metas = new Node("MetaKeys");
        foreach (var meta in map.MetaKeys)
        {
            if (meta.MetaMode == 0)
            {
                continue;
            }

            var node = new Node((32 - System.Numerics.BitOperations.TrailingZeroCount(meta.MetaMode)).ToString(CultureInfo.InvariantCulture));
            if (ControlNodes(map, meta.Control) is { } controlNodes)
            {
                node.Children.AddRange(controlNodes);
                metas.Children.Add(node);
            }
        }

        var bindings = new Node("Bindings");
        foreach (var inputMap in map.InputMapIds)
        {
            var bound = map.BindingsOf(inputMap);
            if (bound.Count == 0 || names.InputMapName(inputMap) is not { } mapName)
            {
                continue;
            }

            var mapNode = new Node(mapName);
            foreach (var (control, action) in bound)
            {
                if (names.ActionName(action) is not { } actionName || ControlNodes(map, control.Control) is not { } controlNodes)
                {
                    continue;
                }

                var node = new Node(actionName);
                node.Children.AddRange(controlNodes);
                var activation = control.Activation & 0x7FFFFFFFu;
                if (control.MetaMode != 0 || activation != RetailQualifiedControl.Click)
                {
                    node.Children.Add(new Node(string.Create(CultureInfo.InvariantCulture, $"0x{ReverseBits(control.MetaMode):X8}")));
                }

                if (activation != RetailQualifiedControl.Click && NameOfActivation(activation) is { } activationName)
                {
                    node.Children.Add(new Node(activationName));
                }

                mapNode.Children.Add(node);
            }

            bindings.Children.Add(mapNode);
        }

        var writer = new Writer();
        writer.FormatSubNodes([root, devices, metas, bindings]);
        return writer.Text;
    }

    /// <summary>
    /// Reads retail's text into a new map whose input maps conflict as <paramref name="conflicts"/> says. Any problem rejects the file (<see cref="RetailKeymapReadResult.Map"/> null);
    /// <paramref name="actions"/> (null skips them) checks each action's input map and toggle type.
    /// </summary>
    public static RetailKeymapReadResult Parse(string text, IRetailKeymapNames names, RetailActionMap? actions, Func<uint, IReadOnlyList<uint>>? conflicts)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(names);
        var problems = new List<string>();
        var nodes = ParseNodes(text, problems);
        if (problems.Count > 0)
        {
            return new RetailKeymapReadResult(null, problems);
        }

        if (nodes.Count == 0)
        {
            return new RetailKeymapReadResult(null, ["line 1: the file has no map name node"]);
        }

        var root = nodes[0];
        var map = new RetailMasterInputMap(conflicts, root.Name);
        if (root.Children.Count > 0 && TryParseGuid(root.Children[0].Name, out var mapGuid))
        {
            map.Guid = mapGuid;
        }
        else
        {
            problems.Add($"line {root.Line}: the map {root.Name} has no valid GUID");
        }

        var devices = nodes.FirstOrDefault(static n => n.Name == "Devices");
        var metas = nodes.FirstOrDefault(static n => n.Name == "MetaKeys");
        var bindings = nodes.FirstOrDefault(static n => n.Name == "Bindings");
        if (devices is null)
        {
            problems.Add("the file has no Devices section");
        }
        else
        {
            foreach (var device in devices.Children)
            {
                var type = DeviceNames.FirstOrDefault(d => d.Name == device.Name).Type;
                if (type == RetailDeviceType.Invalid || device.Children.Count == 0 || !TryParseGuid(device.Children[0].Name, out var guid))
                {
                    problems.Add($"line {device.Line}: invalid device {device.Name}");
                    continue;
                }

                map.AddDevice(new RetailDevice(type, guid));
            }
        }

        if (metas is null)
        {
            problems.Add("the file has no MetaKeys section");
        }
        else
        {
            foreach (var meta in metas.Children)
            {
                if (!int.TryParse(meta.Name, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < 1 || n > 32)
                {
                    problems.Add($"line {meta.Line}: invalid meta key flags {meta.Name}");
                    continue;
                }

                if (!TryControl(map, meta.Children, 0, out var control, out _))
                {
                    problems.Add($"line {meta.Line}: invalid control specification for meta key {meta.Name}");
                    continue;
                }

                if (!map.AddMetaKey(new RetailMetaKey(control, 1u << (32 - n))))
                {
                    problems.Add($"line {meta.Line}: the control of meta key {meta.Name} is a meta key already");
                }
            }
        }

        if (bindings is null)
        {
            problems.Add("the file has no Bindings section");
        }
        else
        {
            var seen = new HashSet<uint>();
            foreach (var inputMapNode in bindings.Children)
            {
                if (!names.TryInputMap(inputMapNode.Name, out var inputMap) || !seen.Add(inputMap))
                {
                    problems.Add($"line {inputMapNode.Line}: invalid or repeated input map name {inputMapNode.Name}");
                    continue;
                }

                foreach (var bindingNode in inputMapNode.Children)
                {
                    ReadBinding(map, names, actions, inputMap, bindingNode, problems);
                }
            }
        }

        return problems.Count == 0 ? new RetailKeymapReadResult(map, problems) : new RetailKeymapReadResult(null, problems);
    }

    /// <summary><c>BitUtils::ReverseBits</c> (11.6096 0x0068D710): bit 31 becomes bit 0 and so on.</summary>
    public static uint ReverseBits(uint bits)
    {
        var reversed = 0u;
        for (var i = 0; i < 32; i++)
        {
            reversed = (reversed << 1) | ((bits >> i) & 1u);
        }

        return reversed;
    }

    /// <summary>The name <c>SubControlIndexToString</c> gives a sub-control, or null.</summary>
    public static string? NameOfSubControl(int subControl) => subControl >= 0 && subControl < SubControlNames.Length ? SubControlNames[subControl] : null;

    /// <summary>The name <c>ControlActivationTypeToString</c> (0x0068B940) gives an activation, or null.</summary>
    public static string? NameOfActivation(uint activation)
    {
        foreach (var (value, name) in ActivationNames)
        {
            if (value == activation)
            {
                return name;
            }
        }

        return null;
    }

    private static void ReadBinding(RetailMasterInputMap map, IRetailKeymapNames names, RetailActionMap? actions, uint inputMap, Node node, List<string> problems)
    {
        if (!names.TryAction(node.Name, out var action))
        {
            problems.Add($"line {node.Line}: unknown action name {node.Name}");
            return;
        }

        if (!TryControl(map, node.Children, 0, out var control, out var next))
        {
            problems.Add($"line {node.Line}: invalid control specification for {node.Name}");
            return;
        }

        var meta = 0u;
        var activation = RetailQualifiedControl.Click;
        if (next < node.Children.Count)
        {
            var hex = node.Children[next].Name;
            if (!hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                || !uint.TryParse(hex.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var reversed))
            {
                problems.Add($"line {node.Line}: invalid meta key flags {hex}");
                return;
            }

            meta = ReverseBits(reversed);
            next++;
        }

        if (next < node.Children.Count)
        {
            var name = node.Children[next].Name;
            var found = ActivationNames.FirstOrDefault(a => a.Name == name);
            if (found.Name is null)
            {
                problems.Add($"line {node.Line}: invalid activation name {name}");
                return;
            }

            activation = found.Activation;
        }

        if (actions is not null && action != 1)
        {
            if (!actions.TryGetAction(inputMap, action, out var defined))
            {
                problems.Add($"line {node.Line}: the action {node.Name} is not allowed in its input map");
                return;
            }

            if (defined.Toggle is RetailToggleType.AutoRepeat or RetailToggleType.Continuous && (activation & 0xA9u) == 0)
            {
                problems.Add($"line {node.Line}: the activation of {node.Name} does not suit its toggle type");
                return;
            }
        }

        map.AddMapping(inputMap, action, new RetailQualifiedControl(control, meta, activation), RetailMasterInputMap.NoCheck);
    }

    private static bool TryControl(RetailMasterInputMap map, List<Node> nodes, int start, out RetailControl control, out int next)
    {
        control = default;
        next = start;
        if (nodes.Count < start + 2 || !int.TryParse(nodes[start].Name, NumberStyles.None, CultureInfo.InvariantCulture, out var device) || device < 0 || device >= map.Devices.Count)
        {
            return false;
        }

        if (!DirectInputNames.TryGetSemantic(map.Devices[device].Type, nodes[start + 1].Name, out var semantic))
        {
            return false;
        }

        next = start + 2;
        var sub = 0;
        if (next < nodes.Count && Array.IndexOf(SubControlNames, nodes[next].Name) is var index and > 0)
        {
            sub = index;
            next++;
        }

        control = new RetailControl(((uint)semantic << 16) | ((uint)sub << 8) | (uint)device);
        return true;
    }

    private static List<Node>? ControlNodes(RetailMasterInputMap map, RetailControl control)
    {
        if (DirectInputNames.NameOf(map.DeviceTypeOf(control), control.Semantic) is not { } name)
        {
            return null;
        }

        var nodes = new List<Node> { new(control.DeviceIndex.ToString(CultureInfo.InvariantCulture)), new(name) };
        if (control.SubControl != 0 && NameOfSubControl(control.SubControl) is { } sub)
        {
            nodes.Add(new Node(sub));
        }

        return nodes;
    }

    private static string NameOfDevice(RetailDeviceType type) => DeviceNames.FirstOrDefault(d => d.Type == type).Name ?? "Invalid";

    // Turbine_GUID::ToString writes %08X-%04hX-%04hX-%02X%02X-%02X%02X%02X%02X%02X%02X: .NET's "D" form in upper case.
    private static Node GuidNode(Guid guid) =>
        new(guid == SysKeyboard ? "GUID_SysKeyboard" : guid == SysMouse ? "GUID_SysMouse" : guid == Virtual ? "GUID_Virtual" : guid.ToString("D", CultureInfo.InvariantCulture).ToUpperInvariant());

    // ReadGuidFromFileNode compares the three names with _stricmp, then reads Turbine_GUID::Convert's form.
    private static bool TryParseGuid(string text, out Guid guid)
    {
        if (string.Equals(text, "GUID_SysMouse", StringComparison.OrdinalIgnoreCase))
        {
            guid = SysMouse;
            return true;
        }

        if (string.Equals(text, "GUID_SysKeyboard", StringComparison.OrdinalIgnoreCase))
        {
            guid = SysKeyboard;
            return true;
        }

        if (string.Equals(text, "GUID_Virtual", StringComparison.OrdinalIgnoreCase))
        {
            guid = Virtual;
            return true;
        }

        return Guid.TryParseExact(text, "D", out guid);
    }

    private static bool EndsBareName(char c) => char.IsWhiteSpace(c) || c is ',' or '"' or '#' or '(' or ')' or '[' or ']' or '{' or '}';

    /// <summary>
    /// <c>PFileParser</c>'s writer, re-expressed with the parser's state fields: <c>FormatSubNodes</c> (11.6096 0x006BAB00), <c>FormatNode</c> (0x006BB5C0), <c>CheckWrapTree</c> (0x006BABF0),
    /// <c>InsertComments</c> (0x006BB420), <c>MaybeIndent</c>, <c>InsertSeparator</c> and <c>PutQuotedString</c> (0x006BAE50).
    /// </summary>
    private sealed class Writer
    {
        private readonly StringBuilder _text = new();
        private int _indentation;
        private bool _separateSubnodes = true;
        private bool _firstSubnode;
        private bool _wantBlank;

        public string Text => _text.ToString();

        public void FormatSubNodes(IReadOnlyList<Node> nodes)
        {
            _firstSubnode = true;
            foreach (var node in nodes)
            {
                if (_indentation == 0)
                {
                    _wantBlank = true;
                }

                FormatNode(node);
                _firstSubnode = false;
            }
        }

        private void FormatNode(Node node)
        {
            var wrap = _separateSubnodes && CheckWrapTree(node, WrapWidth, WrapDepth) > WrapWidth;
            if (_wantBlank || (!_firstSubnode && wrap))
            {
                _wantBlank = false;
                if (node.Comment.Length == 0)
                {
                    _text.Append('\n');
                }
            }

            InsertComments(node);
            MaybeIndent();
            PutQuotedString(node.Name);
            if (node.Children.Count > 0)
            {
                var outer = _separateSubnodes;
                _separateSubnodes = wrap;
                InsertSeparator();
                MaybeIndent();
                _text.Append('[');
                InsertSeparator();
                _indentation++;
                FormatSubNodes(node.Children);
                _indentation--;
                MaybeIndent();
                _text.Append(']');
                _wantBlank = _separateSubnodes;
                _separateSubnodes = outer;
            }

            InsertSeparator();
        }

        // The name's length, plus 6 and the sub-nodes' lengths when it has any, with no indentation; it stops counting past maxChars. A sub-node with a comment, or a tree deeper
        // than maxDepth levels, counts as maxChars + 1.
        private static int CheckWrapTree(Node node, int maxChars, int maxDepth)
        {
            if (maxDepth == 0)
            {
                return maxChars + 1;
            }

            var length = node.Name.Length;
            if (node.Children.Count == 0)
            {
                return length;
            }

            length += 6;
            foreach (var child in node.Children)
            {
                if (length > maxChars)
                {
                    return length;
                }

                if (child.Comment.Length != 0)
                {
                    return maxChars + 1;
                }

                length += CheckWrapTree(child, maxChars - length, maxDepth - 1);
            }

            return length;
        }

        // A '#' starts the comment and each line after a line feed; a comment that does not end in a line feed gets one.
        private void InsertComments(Node node)
        {
            if (node.Comment.Length == 0)
            {
                return;
            }

            if (!_firstSubnode)
            {
                _text.Append('\n');
            }

            MaybeIndent();
            _text.Append('#');
            var lineStart = false;
            foreach (var c in node.Comment)
            {
                if (lineStart)
                {
                    MaybeIndent();
                    _text.Append('#');
                }

                _text.Append(c);
                lineStart = c == '\n';
            }

            if (!lineStart)
            {
                _text.Append('\n');
            }
        }

        private void MaybeIndent()
        {
            if (_separateSubnodes)
            {
                for (var i = 0; i < _indentation; i++)
                {
                    _text.Append(Indent);
                }
            }
        }

        private void InsertSeparator() => _text.Append(_separateSubnodes ? '\n' : ' ');

        private void PutQuotedString(string name)
        {
            var quoted = name.Length == 0 || name.Any(static c => c is '\t' or ' ' or '#' or '(' or ')' or ',' or '[' or ']' or '{' or '}');
            if (quoted)
            {
                _text.Append('"');
            }

            foreach (var c in name)
            {
                if (c is '\n' or '\r' or '"' or '\\')
                {
                    _text.Append('\\');
                }

                _text.Append(c);
            }

            if (quoted)
            {
                _text.Append('"');
            }
        }
    }

    private static List<Node> ParseNodes(string text, List<string> problems)
    {
        var top = new List<Node>();
        var stack = new Stack<Node>();
        Node? last = null;
        var line = 1;
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '\n')
            {
                line++;
                i++;
            }
            else if (char.IsWhiteSpace(c) || c == ',')
            {
                i++;
            }
            else if (c == '#')
            {
                while (i < text.Length && text[i] != '\n')
                {
                    i++;
                }
            }
            else if (c == '[')
            {
                if (last is null)
                {
                    problems.Add($"line {line}: a '[' with no node before it");
                    return top;
                }

                stack.Push(last);
                last = null;
                i++;
            }
            else if (c == ']')
            {
                if (stack.Count == 0)
                {
                    problems.Add($"line {line}: a ']' with no '[' open");
                    return top;
                }

                last = stack.Pop();
                i++;
            }
            else
            {
                var nodeLine = line;
                var name = new StringBuilder();
                if (c == '"')
                {
                    i++;
                    while (true)
                    {
                        if (i >= text.Length || text[i] == '\n')
                        {
                            problems.Add($"line {nodeLine}: unterminated string");
                            return top;
                        }

                        if (text[i] == '"')
                        {
                            i++;
                            break;
                        }

                        if (text[i] == '\\' && ++i >= text.Length)
                        {
                            problems.Add($"line {line}: unexpected end of file after '\\'");
                            return top;
                        }

                        line += text[i] == '\n' ? 1 : 0;
                        name.Append(text[i++]);
                    }
                }
                else
                {
                    while (i < text.Length && (text[i] == '\\' || !EndsBareName(text[i])))
                    {
                        if (text[i] == '\\' && ++i >= text.Length)
                        {
                            problems.Add($"line {line}: unexpected end of file after '\\'");
                            return top;
                        }

                        line += text[i] == '\n' ? 1 : 0;
                        name.Append(text[i++]);
                    }

                    if (name.Length == 0)
                    {
                        problems.Add($"line {line}: an unexpected '{text[i]}'");
                        return top;
                    }
                }

                var node = new Node(name.ToString()) { Line = nodeLine };
                if (stack.Count == 0)
                {
                    top.Add(node);
                }
                else
                {
                    stack.Peek().Children.Add(node);
                }

                last = node;
            }
        }

        if (stack.Count != 0)
        {
            problems.Add($"line {line}: {stack.Count} '[' not closed at the end of the file");
        }

        return top;
    }

    private sealed class Node(string name)
    {
        public string Name { get; } = name;

        public int Line { get; init; }

        public List<Node> Children { get; } = [];

        public string Comment { get; set; } = string.Empty;
    }
}

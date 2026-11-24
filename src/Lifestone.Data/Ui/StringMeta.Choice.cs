using System.Text;

namespace Lifestone.Data.Ui;

/// <summary>
/// The meta-language's numbered labels and choice blocks (retail-gap S15; the duration of <c>TimeUtils::QueryDuration</c> is the first string that needs them), re-expressed by function name
/// (no decompiled code is copied).
/// </summary>
/// <remarks>
/// <para><b>Parse</b> (<c>_stringmeta_lex</c> 11.6096 0x0067FAC0, <c>stringmeta_parse</c> 0x0067EFE0): outside a block a text run, a variable (between the marks), a <c>{</c> that opens a block, or a
/// numbered label <c>#n:</c> before a variable or a <c>{</c>, which gives that variable or block the ID n (<c>wcstol</c> of the digits, so it may be negative; unlabelled is ID 0). Inside a block
/// (<c>r_ChoiceBlockBegin</c> 0x0067EF30): text runs, <c>|</c> between alternatives (it makes no node), and <c>[flags]</c>, which <c>r_Flags</c> (0x0067E7A0) gives the text node just added; the block
/// ends at <c>}</c> (<c>r_ChoiceBlockEnd</c> 0x0067E8D0, which first runs <c>CheckForErrorsInChoiceBlock</c> 0x0067E7F0: two alternatives with no flags are retail's error).</para>
/// <para><b>A variable's flags</b> (<c>r_Var</c> 0x0067EAB0): a value with an unescaped <c>[</c> carries the letters inside the brackets (spaces dropped; <c>M</c> and <c>F</c> stand for the gender
/// meta letters, which are not read: unsupported when a block reads them); a value without one gets <c>1</c> when it is wholly a base-10 integer (<c>wcstol</c> to its end; the empty string is 0)
/// that <c>StringTableMetaLanguage::IsNumberSingular</c> (0x0067C7C0) calls singular, and <c>b</c> when it is empty.</para>
/// <para><b>Render</b> (<c>RenderNodes</c> 0x0067D3C0): the variables are collected first, so a block may stand before its variable. Two variables with one non-zero ID, two unlabelled variables in a
/// string with an unlabelled block, a labelled block with no variable of its ID and an unlabelled block with neither an unlabelled nor a <c>#-1:</c> variable are retail's render errors. Then in
/// order: text as it is, a variable's shown value unless its ID is negative (it only drives blocks), and a block's chosen alternative's text (<c>ChooseChoice</c> 0x0067D1E0 over
/// <c>GetMatchScore</c> 0x0067D080: an alternative with no flags scores 1; otherwise each letter the variable has and each <c>!L</c> whose L it lacks scores 2; the last alternative with the best score
/// above 0 wins; none: nothing). A block binds the first variable of its ID; an unlabelled block with no unlabelled variable binds the first <c>#-1:</c> variable.</para>
/// </remarks>
public static partial class StringMeta
{
    private enum NodeKind
    {
        Text,
        Variable,
        Block,
    }

    private sealed class Node(NodeKind kind, string text, int id)
    {
        public NodeKind Kind { get; } = kind;

        /// <summary>A text node's text, or a variable's shown value (escapes kept).</summary>
        public string Text { get; } = text;

        public int Id { get; } = id;

        /// <summary>A variable's or an alternative's flags.</summary>
        public string Flags { get; set; } = string.Empty;

        /// <summary>A variable whose flags hold gender meta letters (<c>M</c>, <c>F</c>), which Lifestone does not expand.</summary>
        public bool GenderLetters { get; set; }

        /// <summary>A block's alternatives (text nodes with their flags).</summary>
        public List<Node> Alternatives { get; } = [];
    }

    /// <summary>
    /// Renders a table string's parts and variable values the way retail's meta-language does for the supported subset (the class remarks): the text is returned with its escapes (unescaping is
    /// the caller's last step).
    /// </summary>
    /// <param name="parts">The string's text parts (<c>StringTableString::m_strings</c>).</param>
    /// <param name="values">The value of each variable, in the string's variable order (escaped meta text).</param>
    /// <param name="problem">Why the string was not rendered, or null.</param>
    /// <param name="syntaxError">True when <paramref name="problem"/> is one of retail's own errors, which retail reports as a render failure; false when it is a construct the subset does not render.</param>
    /// <param name="isNumberSingular">The language's singular rule (<see cref="UiLanguageInfo.IsNumberSingular"/>), or null for retail's fallback without a LanguageInfo: only 1.</param>
    /// <returns>The rendered text, or null when it was not rendered.</returns>
    internal static string? Render(IReadOnlyList<string> parts, IReadOnlyList<string> values, out string? problem, out bool syntaxError, Func<int, bool>? isNumberSingular = null)
    {
        syntaxError = false;
        var input = LoadTokenizer(parts, values);
        if (!TryParse(input, isNumberSingular ?? (static n => n == 1), out var nodes, out problem, out syntaxError))
        {
            return null;
        }

        return RenderNodes(nodes, out problem, out syntaxError) is { } text ? TrimExcessSpaces(text) : null;
    }

    private static bool TryParse(string input, Func<int, bool> isNumberSingular, out List<Node> nodes, out string? problem, out bool syntaxError)
    {
        nodes = [];
        syntaxError = false;
        problem = null;
        var i = 0;
        while (i < input.Length)
        {
            var label = 0;
            if (IsNumberLabel(input, i))
            {
                label = ReadLabel(input, ref i);
            }

            var c = input[i];
            if (c == VariableMark)
            {
                var end = input.IndexOf(VariableMark, i + 1);
                end = end < 0 ? input.Length : end;
                if (!TryVariable(input.AsSpan(i + 1, end - i - 1), label, isNumberSingular, out var variable, out problem))
                {
                    syntaxError = true;
                    return false;
                }

                nodes.Add(variable);
                i = end + 1;
                continue;
            }

            if (c == '{' && i + 1 < input.Length && input[i + 1] == '{')
            {
                problem = $"an outside-information block '{{{{...}}}}' at {i}";
                return false;
            }

            if (c == '^')
            {
                problem = $"a capitalisation mark '^' at {i}";
                return false;
            }

            if (c == '{')
            {
                if (!TryBlock(input, ref i, label, out var block, out problem, out syntaxError))
                {
                    return false;
                }

                nodes.Add(block);
                continue;
            }

            // Text: up to a variable, a special character or a label; an escape keeps its backslash and the next character.
            var text = new StringBuilder();
            while (i < input.Length && input[i] != VariableMark && input[i] is not ('{' or '^') && !IsNumberLabel(input, i))
            {
                if (input[i] == '\\' && i + 1 < input.Length && IsEscapeChar(input[i + 1]))
                {
                    text.Append('\\');
                    i++;
                }

                text.Append(input[i]);
                i++;
            }

            nodes.Add(new Node(NodeKind.Text, text.ToString(), 0));
        }

        return true;
    }

    /// <summary>A choice block from its <c>{</c> to its <c>}</c>: text runs, <c>|</c> and flags for the text just added.</summary>
    private static bool TryBlock(string input, ref int i, int label, out Node block, out string? problem, out bool syntaxError)
    {
        block = new Node(NodeKind.Block, string.Empty, label);
        syntaxError = false;
        problem = null;
        var open = i;
        i++;
        while (i < input.Length)
        {
            var c = input[i];
            if (c == '}')
            {
                i++;
                if (block.Alternatives.Count(static a => a.Flags.Length == 0) > 1)
                {
                    problem = "multiple default choices in this block (retail's CheckForErrorsInChoiceBlock)";
                    syntaxError = true;
                    return false;
                }

                return true;
            }

            if (c == '|')
            {
                i++;
                continue;
            }

            if (c == '[')
            {
                var close = IndexOfUnescaped(input.AsSpan(i + 1), ']');
                if (close < 0 || block.Alternatives.Count == 0)
                {
                    problem = close < 0 ? $"a choice block's flags at {i} have no ']' (retail's syntax error)" : $"a choice block's flags at {i} follow no text in the block, so they would land on a node outside it";
                    syntaxError = close < 0;
                    return false;
                }

                block.Alternatives[^1].Flags = input.Substring(i + 1, close);
                i += close + 2;
                continue;
            }

            if (c is '{' or VariableMark)
            {
                problem = c == '{' ? $"a choice block nested in the block at {open}" : $"a variable inside the choice block at {open}";
                return false;
            }

            var text = new StringBuilder();
            while (i < input.Length && input[i] is not ('}' or '|' or '[' or '{' or VariableMark))
            {
                if (input[i] == '\\' && i + 1 < input.Length && IsEscapeChar(input[i + 1]))
                {
                    text.Append('\\');
                    i++;
                }

                text.Append(input[i]);
                i++;
            }

            block.Alternatives.Add(new Node(NodeKind.Text, text.ToString(), 0));
        }

        problem = $"the choice block at {open} has no '}}' (retail's syntax error)";
        syntaxError = true;
        return false;
    }

    /// <summary>A variable node: its shown value (<see cref="TryRenderVariable"/>) and its flags (<c>r_Var</c>).</summary>
    private static bool TryVariable(ReadOnlySpan<char> value, int label, Func<int, bool> isNumberSingular, out Node variable, out string? problem)
    {
        var shown = new StringBuilder(value.Length);
        variable = null!;
        if (!TryRenderVariable(value, shown, out problem))
        {
            return false;
        }

        variable = new Node(NodeKind.Variable, shown.ToString(), label);
        var bracket = IndexOfUnescaped(value, '[');
        if (bracket < 0)
        {
            var flags = string.Empty;
            if (TryWcstolWhole(value, out var number) && isNumberSingular(number))
            {
                flags += "1";
            }

            if (value.IsEmpty)
            {
                flags += "b";
            }

            variable.Flags = flags;
            return true;
        }

        var close = IndexOfUnescaped(value[(bracket + 1)..], ']');
        var letters = new StringBuilder();
        foreach (var c in value.Slice(bracket + 1, close))
        {
            if (c is 'M' or 'F')
            {
                variable.GenderLetters = true;
            }

            if (c != ' ')
            {
                letters.Append(c);
            }
        }

        variable.Flags = letters.ToString();
        return true;
    }

    /// <summary>
    /// <c>wcstol(value, &amp;end, 10)</c> with "integer" meaning the end is the string's end: leading white space and a sign are taken; the empty string is the integer 0; a string with no digits
    /// otherwise is no integer. The value saturates at the 32-bit range, as <c>long</c> does in the client.
    /// </summary>
    internal static bool TryWcstolWhole(ReadOnlySpan<char> value, out int number)
    {
        number = 0;
        if (value.IsEmpty)
        {
            return true;
        }

        var i = 0;
        while (i < value.Length && value[i] is ' ' or '\t' or '\n' or '\v' or '\f' or '\r')
        {
            i++;
        }

        var negative = false;
        if (i < value.Length && value[i] is '+' or '-')
        {
            negative = value[i] == '-';
            i++;
        }

        var digits = i;
        long magnitude = 0;
        while (i < value.Length && char.IsAsciiDigit(value[i]))
        {
            magnitude = Math.Min((magnitude * 10) + (value[i] - '0'), (long)int.MaxValue + 1);
            i++;
        }

        if (i == digits)
        {
            return false; // no digits: wcstol's end is the start, which is not the string's end
        }

        var signed = negative ? -magnitude : magnitude;
        number = (int)Math.Clamp(signed, int.MinValue, int.MaxValue);
        return i == value.Length;
    }

    /// <summary>The label's number (<c>#</c>, blanks, an optional minus, digits, blanks, <c>:</c>, blanks); <paramref name="i"/> moves to what the label names.</summary>
    private static int ReadLabel(string input, ref int i)
    {
        var j = SkipBlanks(input, i + 1);
        var negative = false;
        if (input[j] == '-')
        {
            negative = true;
            j = SkipBlanks(input, j + 1);
        }

        long magnitude = 0;
        while (char.IsAsciiDigit(input[j]))
        {
            magnitude = Math.Min((magnitude * 10) + (input[j] - '0'), (long)int.MaxValue + 1);
            j++;
        }

        j = SkipBlanks(input, j);
        i = SkipBlanks(input, j + 1); // past the ':'
        return (int)Math.Clamp(negative ? -magnitude : magnitude, int.MinValue, int.MaxValue);
    }

    /// <summary><c>RenderNodes</c>'s binding checks, then the nodes in order.</summary>
    private static string? RenderNodes(List<Node> nodes, out string? problem, out bool syntaxError)
    {
        syntaxError = false;
        problem = null;
        var variables = nodes.Where(static n => n.Kind == NodeKind.Variable).ToList();
        var blocks = nodes.Where(static n => n.Kind == NodeKind.Block).ToList();
        var ids = new HashSet<int>();
        foreach (var v in variables)
        {
            if (v.Id != 0 && !ids.Add(v.Id))
            {
                problem = $"multiple variables with the same ID {v.Id}; ambiguity (retail's RenderNodes)";
                syntaxError = true;
                return null;
            }
        }

        if (blocks.Any(static b => b.Id == 0) && variables.Count(static v => v.Id == 0) > 1)
        {
            problem = "multiple un-numbered variables; ambiguity (retail's RenderNodes)";
            syntaxError = true;
            return null;
        }

        var result = new StringBuilder();
        foreach (var node in nodes)
        {
            switch (node.Kind)
            {
                case NodeKind.Text:
                    result.Append(node.Text);
                    break;
                case NodeKind.Variable:
                    if (node.Id >= 0)
                    {
                        result.Append(node.Text);
                    }

                    break;
                case NodeKind.Block:
                    var bound = variables.FirstOrDefault(v => v.Id == node.Id) ?? (node.Id == 0 ? variables.FirstOrDefault(static v => v.Id == -1) : null);
                    if (bound is null)
                    {
                        problem = node.Id != 0 ? $"no variable has the same ID {node.Id} as this choice block (retail's RenderNodes)" : "no default variable exists to match with this default choice block (retail's RenderNodes)";
                        syntaxError = true;
                        return null;
                    }

                    if (bound.GenderLetters)
                    {
                        problem = "a choice block driven by gender meta letters (M, F: StringTableMetaLanguage::GetMaleMetaLetters, GetFemaleMetaLetters are not read)";
                        return null;
                    }

                    if (ChooseChoice(bound.Flags, node.Alternatives) is { } chosen)
                    {
                        result.Append(chosen.Text);
                    }

                    break;
            }
        }

        return result.ToString();
    }

    /// <summary><c>ChooseChoice</c> (11.6096 0x0067D1E0): the last alternative whose score is at least the best so far and above 0, or null.</summary>
    private static Node? ChooseChoice(string flags, List<Node> alternatives)
    {
        Node? chosen = null;
        var best = -1;
        foreach (var alternative in alternatives)
        {
            var score = GetMatchScore(flags, alternative.Flags);
            if (score >= best && score > 0)
            {
                chosen = alternative;
                best = score;
            }
        }

        return chosen;
    }

    /// <summary>
    /// <c>GetMatchScore</c> (11.6096 0x0067D080): 1 for an alternative with no flags; otherwise 2 for each letter of <paramref name="match"/> that <paramref name="flags"/> holds and 2 for each
    /// <c>!L</c> whose L it does not hold.
    /// </summary>
    internal static int GetMatchScore(string flags, string match)
    {
        if (match.Length == 0)
        {
            return 1;
        }

        var score = 0;
        for (var i = 0; i < match.Length; i++)
        {
            if (match[i] == '!')
            {
                i++;
                // A '!' at the end reads the terminator, which wcschr always finds: no score.
                if (i < match.Length && !flags.Contains(match[i], StringComparison.Ordinal))
                {
                    score += 2;
                }
            }
            else if (flags.Contains(match[i], StringComparison.Ordinal))
            {
                score += 2;
            }
        }

        return score;
    }
}

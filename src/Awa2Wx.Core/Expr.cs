using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Awa2Wx.Core;

public static class Expr
{
    private static readonly string[] Forbidden =
    [
        "=>", "new ", "Store.", "LensText.", "Invariant", ".ToString(", "await ", "string.", "System.",
        "?.", "@inject", "typeof ", "lock (", "using (",
    ];

    private static readonly Regex AssignmentRegex = new("(?<![=!<>])=(?!=)", RegexOptions.Compiled);

    /// <summary>True when <see cref="Validate"/> would reject the expression because it contains a forbidden C#-only token.</summary>
    public static bool ContainsForbidden(string expression)
    {
        foreach (string token in Forbidden)
        {
            if (expression.Contains(token, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    public static string Validate(string expression, string where)
    {
        string expr = expression.Trim();
        if (expr.Length == 0) throw new CompileException($"Empty expression in {where}.");
        foreach (string token in Forbidden)
        {
            if (expr.Contains(token, StringComparison.Ordinal))
            {
                throw new CompileException($"Unsupported C# construct '{token.Trim()}' in {where}: '{expr}'. The demo subset accepts JS-compatible expressions only.");
            }
        }
        if (AssignmentRegex.IsMatch(expr))
        {
            throw new CompileException($"Assignment is not allowed in {where}: '{expr}'.");
        }
        return expr;
    }

    /// <summary>Splits a comma separated argument list at top level (outside quotes/parens).</summary>
    public static List<string> SplitArgs(string args)
    {
        var list = new List<string>();
        if (string.IsNullOrWhiteSpace(args)) return list;
        var sb = new StringBuilder();
        int depth = 0;
        char quote = '\0';
        for (int i = 0; i < args.Length; i++)
        {
            char c = args[i];
            if (quote != '\0')
            {
                sb.Append(c);
                if (c == '\\' && i + 1 < args.Length)
                {
                    sb.Append(args[++i]);
                    continue;
                }
                if (c == quote) quote = '\0';
                continue;
            }
            if (c == '\'' || c == '"')
            {
                quote = c;
                sb.Append(c);
                continue;
            }
            if (c == '(' || c == '[' || c == '{') depth++;
            else if (c == ')' || c == ']' || c == '}') depth--;
            if (c == ',' && depth == 0)
            {
                list.Add(sb.ToString().Trim());
                sb.Clear();
                continue;
            }
            sb.Append(c);
        }
        if (sb.Length > 0) list.Add(sb.ToString().Trim());
        return list;
    }

    public static string LowerFirst(string value)
    {
        if (string.IsNullOrEmpty(value)) return value;
        return char.ToLowerInvariant(value[0]) + value[1..];
    }
}

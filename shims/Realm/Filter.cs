using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Realms;

/// <summary>
/// Parses the commonly used parts of Realm Query Language.
/// </summary>
internal sealed partial class FilterParser
{
    private readonly List<string> tokens;
    private readonly object?[] arguments;
    private int position;

    private delegate object? Accessor(object item);

    private FilterParser(string text, object?[] arguments)
    {
        this.arguments = arguments;
        tokens = tokenPattern().Matches(text).Select(m => m.Value.Trim()).Where(t => t.Length > 0).ToList();

        if (tokens.Sum(t => t.Length) != text.Count(c => !char.IsWhiteSpace(c)) + tokens.Where(t => t[0] is '\'' or '"').Sum(t => t.Count(char.IsWhiteSpace)))
            throw new RealmException($"Invalid predicate: {text}");
    }

    [GeneratedRegex("""\s*("(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)*'|\$\d+|-?\d+(?:\.\d+)?|[@A-Za-z_][\w.@]*(?:\[c\])?|&&|\|\||==|!=|<>|<=|>=|=|<|>|!|\(|\)|\{|\}|,)\s*""")]
    private static partial Regex tokenPattern();

    public static Func<object, bool> Parse(string text, object?[] arguments)
    {
        var parser = new FilterParser(text, arguments);
        var result = parser.parseOr();
        if (parser.position < parser.tokens.Count)
            throw new RealmException($"Unexpected '{parser.tokens[parser.position]}' in predicate: {text}");
        return result;
    }

    private bool accept(params string[] options)
    {
        if (position >= tokens.Count || !options.Contains(tokens[position], StringComparer.OrdinalIgnoreCase))
            return false;

        position++;
        return true;
    }

    private string next() => position < tokens.Count ? tokens[position++] : throw new RealmException("Unexpected end of predicate.");

    private void expect(string token)
    {
        if (!accept(token))
            throw new RealmException($"Expected '{token}' in predicate.");
    }

    private Func<object, bool> parseOr()
    {
        var left = parseAnd();

        while (accept("||", "OR"))
        {
            var (first, second) = (left, parseAnd());
            left = item => first(item) || second(item);
        }

        return left;
    }

    private Func<object, bool> parseAnd()
    {
        var left = parseUnary();

        while (accept("&&", "AND"))
        {
            var (first, second) = (left, parseUnary());
            left = item => first(item) && second(item);
        }

        return left;
    }

    private Func<object, bool> parseUnary()
    {
        if (accept("!", "NOT"))
        {
            var inner = parseUnary();
            return item => !inner(item);
        }

        if (accept("("))
        {
            var inner = parseOr();
            expect(")");
            return inner;
        }

        if (accept("TRUEPREDICATE")) return _ => true;
        if (accept("FALSEPREDICATE")) return _ => false;

        return parseComparison();
    }

    private Func<object, bool> parseComparison()
    {
        bool all = accept("ALL");
        bool none = !all && accept("NONE");
        if (!all && !none)
            accept("ANY", "SOME");

        var left = parseOperand();
        string op = next().ToUpperInvariant();
        bool ignoreCase = op.EndsWith("[C]", StringComparison.Ordinal);
        if (ignoreCase)
            op = op[..^3];

        Accessor right;

        if (op == "IN" && accept("{"))
        {
            var options = new List<Accessor>();

            while (!accept("}"))
            {
                options.Add(parseOperand());
                accept(",");
            }

            right = item => options.Select(o => o(item)).ToArray();
        }
        else
            right = parseOperand();

        return item =>
        {
            var rights = spread(right(item)).ToArray();
            bool test(object? value) => rights.Any(r => compare(op, value, r, ignoreCase));

            object? value = left(item);
            return all ? spread(value).All(test) : spread(value).Any(test) != none;
        };
    }

    private static IEnumerable<object?> spread(object? value) => value is IEnumerable collection and not string and not byte[] ? collection.Cast<object?>() : [value];

    private Accessor parseOperand()
    {
        string token = next();

        switch (token[0])
        {
            case '$':
                object? argument = arguments[int.Parse(token[1..], CultureInfo.InvariantCulture)];
                return _ => argument;

            case '"':
            case '\'':
                string text = Regex.Unescape(token[1..^1]);
                return _ => text;
        }

        if (char.IsDigit(token[0]) || token[0] == '-')
        {
            object number = token.Contains('.') ? double.Parse(token, CultureInfo.InvariantCulture) : long.Parse(token, CultureInfo.InvariantCulture);
            return _ => number;
        }

        switch (token.ToLowerInvariant())
        {
            case "true": return _ => true;
            case "false": return _ => false;
            case "null": case "nil": return _ => null;
        }

        string[] path = token.Split('.');
        return item => follow(item, path, 0);
    }

    private static object? follow(object? value, string[] path, int index)
    {
        for (; index < path.Length; index++)
        {
            string name = path[index];

            switch (value)
            {
                case null:
                    return null;

                case string text when name is "@count" or "@size":
                    return text.Length;

                case IEnumerable collection when name is "@count" or "@size":
                    return collection.Cast<object?>().Count();

                case IEnumerable collection when name is "@max" or "@min" or "@sum" or "@avg":
                {
                    string[] rest = path[(index + 1)..];
                    double[] values = collection.Cast<object?>().Select(i => Convert.ToDouble(rest.Length == 0 ? i : follow(i, rest, 0))).ToArray();
                    return values.Length == 0 ? null : name switch { "@max" => values.Max(), "@min" => values.Min(), "@sum" => values.Sum(), _ => values.Average() };
                }

                case IEnumerable collection and not string:
                {
                    int current = index;
                    return collection.Cast<object?>().SelectMany(i => spread(follow(i, path, current))).ToArray();
                }

                case RealmObjectBase obj:
                    var property = ModelType.For(obj.GetType()).Find(name);
                    value = property.IsBacklink ? obj.GetType().GetProperty(property.Name)!.GetValue(obj) : obj.RealmReadField(property.Index);
                    break;

                default:
                    throw new RealmException($"Can't access '{name}' of a value.");
            }
        }

        return value;
    }

    private static bool compare(string op, object? left, object? right, bool ignoreCase)
    {
        switch (op)
        {
            case "=":
            case "==":
            case "IN":
                return equal(left, right, ignoreCase);

            case "!=":
            case "<>":
                return !equal(left, right, ignoreCase);

            case "CONTAINS":
            case "BEGINSWITH":
            case "ENDSWITH":
                if (left is not string text || right is not string part) return false;

                var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                return op switch
                {
                    "CONTAINS" => text.Contains(part, comparison),
                    "BEGINSWITH" => text.StartsWith(part, comparison),
                    _ => text.EndsWith(part, comparison),
                };

            case "LIKE":
                return left is string value && right is string pattern
                                            && Regex.IsMatch(value, "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$",
                                                (ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None) | RegexOptions.Singleline);

            case "<": return order(left, right) is < 0;
            case "<=": return order(left, right) is <= 0;
            case ">": return order(left, right) is > 0;
            case ">=": return order(left, right) is >= 0;

            default:
                throw new RealmException($"Unsupported operator '{op}' in predicate.");
        }
    }

    private static bool equal(object? left, object? right, bool ignoreCase)
    {
        if (left == null || right == null) return left == right;
        if (left is string a && right is string b) return string.Equals(a, b, ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        if (left is RealmObjectBase) return ReferenceEquals(left, right);
        if (isNumber(left) && isNumber(right)) return order(left, right) == 0;

        return left.Equals(right);
    }

    private static int? order(object? left, object? right)
    {
        if (left == null || right == null) return null;
        if (left is DateTimeOffset a && right is DateTimeOffset b) return a.CompareTo(b);
        if (!isNumber(left) || !isNumber(right)) return null;

        if (left is float or double or decimal || right is float or double or decimal)
            return Convert.ToDouble(left).CompareTo(Convert.ToDouble(right));

        return Convert.ToInt64(left).CompareTo(Convert.ToInt64(right));
    }

    private static bool isNumber(object value) => value is byte or short or int or long or float or double or decimal || value.GetType().IsEnum;
}

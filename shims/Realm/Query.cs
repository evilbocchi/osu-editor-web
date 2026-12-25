using System.Linq.Expressions;
using System.Reflection;

namespace Realms;

internal sealed class ResultsProvider : IQueryProvider
{
    public static readonly ResultsProvider INSTANCE = new();

    public IQueryable<TElement> CreateQuery<TElement>(Expression expression)
    {
        var finder = new SourceFinder();
        finder.Visit(expression);
        return new Results<TElement>(new QuerySource(finder.Sources.Select(s => s.Store).FirstOrDefault(s => s != null), expression, finder.Sources.ToArray()), expression);
    }

    public IQueryable CreateQuery(Expression expression) => throw new NotSupportedException();
    public object? Execute(Expression expression) => QueryEvaluator.Evaluate(expression);
    public TResult Execute<TResult>(Expression expression) => (TResult)QueryEvaluator.Evaluate(expression)!;

    private sealed class SourceFinder : ExpressionVisitor
    {
        public readonly List<Source> Sources = new();

        protected override Expression VisitConstant(ConstantExpression node)
        {
            if (node.Value is IResults results)
                Sources.Add(results.Source);
            return node;
        }
    }
}

/// <summary>Runs a chain of <see cref="Queryable"/> methods using their counterparts in <see cref="Enumerable"/>.</summary>
internal static class QueryEvaluator
{
    private static readonly Dictionary<MethodInfo, MethodInfo> counterparts = new();
    private static readonly ILookup<string, MethodInfo> enumerable_methods = typeof(Enumerable).GetMethods(BindingFlags.Public | BindingFlags.Static).ToLookup(m => m.Name);

    public static object? Evaluate(Expression expression)
    {
        switch (expression)
        {
            case ConstantExpression constant:
                return constant.Value is IResults results ? results.UntypedSnapshot() : constant.Value;

            case UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression lambda }:
                return ((LambdaExpression)new NullPropagation().Visit(lambda)).Compile();

            case MethodCallExpression call when call.Method.DeclaringType == typeof(Queryable):
                return getCounterpart(call.Method).Invoke(null, BindingFlags.DoNotWrapExceptions, null, call.Arguments.Select(Evaluate).ToArray(), null);

            default:
                return Expression.Lambda(expression).Compile().DynamicInvoke();
        }
    }

    private static MethodInfo getCounterpart(MethodInfo method)
    {
        var definition = method.IsGenericMethod ? method.GetGenericMethodDefinition() : method;

        lock (counterparts)
        {
            if (!counterparts.TryGetValue(definition, out var counterpart))
            {
                string[] parameters = definition.GetParameters().Select(p => describe(p.ParameterType)).ToArray();
                counterparts[definition] = counterpart = enumerable_methods[method.Name].Single(
                    m => m.GetGenericArguments().Length == definition.GetGenericArguments().Length
                         && m.GetParameters().Select(p => p.ParameterType.ToString()).SequenceEqual(parameters));
            }

            return method.IsGenericMethod ? counterpart.MakeGenericMethod(method.GetGenericArguments()) : counterpart;
        }

        static string describe(Type type)
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Expression<>))
                type = type.GetGenericArguments()[0];

            return type.ToString()
                       .Replace("System.Linq.IQueryable", "System.Collections.Generic.IEnumerable")
                       .Replace("System.Linq.IOrderedQueryable", "System.Linq.IOrderedEnumerable");
        }
    }

    /// <summary>
    /// Following a link which is null isn't an error in a query, but makes the comparison it's part of behave as if the resulting value was null.
    /// </summary>
    private sealed class NullPropagation : ExpressionVisitor
    {
        protected override Expression VisitBinary(BinaryExpression node)
        {
            switch (node.NodeType)
            {
                case ExpressionType.Equal:
                case ExpressionType.NotEqual:
                case ExpressionType.LessThan:
                case ExpressionType.LessThanOrEqual:
                case ExpressionType.GreaterThan:
                case ExpressionType.GreaterThanOrEqual:
                    // Null equals only null.
                    bool comparesToNull = isNull(node.Left) || isNull(node.Right);
                    bool resultIfNull = node.NodeType switch
                    {
                        ExpressionType.Equal => comparesToNull,
                        ExpressionType.NotEqual => !comparesToNull,
                        _ => false,
                    };
                    return guard(node, linksIn(node.Left).Concat(linksIn(node.Right)), resultIfNull);

                default:
                    return base.VisitBinary(node);
            }
        }

        protected override Expression VisitMember(MemberExpression node) => node.Type == typeof(bool) ? guard(node, linksIn(node), false) : node;

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            var visited = base.VisitMethodCall(node);
            return node.Type == typeof(bool) ? guard(visited, linksIn(node), false) : visited;
        }

        private static bool isNull(Expression expression) => strip(expression) is ConstantExpression { Value: null };

        private static Expression strip(Expression expression)
        {
            while (expression is UnaryExpression { NodeType: ExpressionType.Convert } convert)
                expression = convert.Operand;
            return expression;
        }

        private static Expression guard(Expression expression, IEnumerable<Expression> links, bool resultIfNull)
        {
            // From the innermost outwards, such that the first link of each chain is checked first.
            foreach (var link in links)
            {
                var nullLiteral = Expression.Constant(null, link.Type);
                expression = resultIfNull
                    ? Expression.OrElse(Expression.Equal(link, nullLiteral), expression)
                    : Expression.AndAlso(Expression.NotEqual(link, nullLiteral), expression);
            }

            return expression;
        }

        /// <summary>All links which need to be followed to obtain a value, beginning with the last.</summary>
        private static IEnumerable<Expression> linksIn(Expression expression)
        {
            var links = new List<Expression>();

            while (true)
            {
                expression = strip(expression);

                var inner = expression switch
                {
                    MemberExpression member => member.Expression,
                    MethodCallExpression { Object: not null } call => call.Object,
                    _ => null,
                };

                if (inner == null)
                    return expression is ParameterExpression ? links : [];

                if (inner is MemberExpression && !inner.Type.IsValueType)
                    links.Add(inner);

                expression = inner;
            }
        }
    }
}

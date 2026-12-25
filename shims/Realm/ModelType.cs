using System.Reflection;

namespace Realms;

internal enum ValueKind : byte
{
    Null = 0,
    Bool,
    Byte,
    Short,
    Int,
    Long,
    Float,
    Double,
    Decimal,
    String,
    Guid,
    Date,
    Binary,
    Link,
    Embedded,
    List,
}

internal sealed class ModelProperty
{
    public required int Index { get; init; }

    /// <summary>The name of the C# property.</summary>
    public required string Name { get; init; }

    /// <summary>The name used for storage.</summary>
    public required string StoredName { get; init; }

    /// <summary>The type of a value, or of an item in the case of lists.</summary>
    public required Type ValueType { get; init; }

    /// <summary>The kind of a value, or of an item in the case of lists.</summary>
    public required ValueKind Kind { get; init; }

    public bool IsNullable { get; init; }
    public bool IsList { get; init; }
    public bool IsPrimaryKey { get; init; }

    /// <summary>For backlinks, the name of the property in <see cref="ValueType"/> which refers to this type.</summary>
    public string? BacklinkProperty { get; init; }

    public bool IsBacklink => BacklinkProperty != null;
    public bool HoldsObjects => !IsBacklink && Kind is ValueKind.Link or ValueKind.Embedded;
}

/// <summary>Describes a class derived from <see cref="RealmObjectBase"/>.</summary>
internal sealed class ModelType
{
    private static readonly Dictionary<Type, ModelType> cache = new();

    public Type Type { get; }
    public string StoredName { get; }
    public bool IsEmbedded { get; }
    public ModelProperty[] Properties { get; }
    public ModelProperty? PrimaryKey { get; }

    private readonly RealmObjectBase prototype;
    private HashSet<Type>? reachable;

    private ModelType(Type type)
    {
        Type = type;
        StoredName = type.GetCustomAttribute<MapToAttribute>()?.Mapping ?? type.Name;
        IsEmbedded = typeof(EmbeddedObject).IsAssignableFrom(type);
        prototype = (RealmObjectBase)Activator.CreateInstance(type, true)!;

        var properties = new List<ModelProperty>();

        foreach (var info in type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (info.GetCustomAttribute<WovenPropertyAttribute>() is not { } woven)
                continue;

            var valueType = info.PropertyType;
            string? backlink = info.GetCustomAttribute<BacklinkAttribute>()?.Property;
            bool isList = backlink == null && valueType.IsGenericType && valueType.GetGenericTypeDefinition() == typeof(IList<>);

            if (backlink != null || isList)
                valueType = valueType.GetGenericArguments()[0];

            properties.Add(new ModelProperty
            {
                Index = woven.Index,
                Name = info.Name,
                StoredName = info.GetCustomAttribute<MapToAttribute>()?.Mapping ?? info.Name,
                ValueType = valueType,
                Kind = kindOf(valueType),
                IsNullable = !valueType.IsValueType || Nullable.GetUnderlyingType(valueType) != null,
                IsList = isList,
                IsPrimaryKey = info.GetCustomAttribute<PrimaryKeyAttribute>() != null,
                BacklinkProperty = backlink,
            });
        }

        Properties = properties.OrderBy(p => p.Index).ToArray();
        PrimaryKey = Properties.SingleOrDefault(p => p.IsPrimaryKey);

        if (Properties.Length == 0)
            throw new InvalidOperationException($"{type} has not been processed by RealmWeaver.");
    }

    public static ModelType For(Type type)
    {
        lock (cache)
        {
            if (!cache.TryGetValue(type, out var result))
                cache[type] = result = new ModelType(type);
            return result;
        }
    }

    public RealmObjectBase Create() => prototype.RealmCreateNew();

    public ModelProperty? TryFind(string name) => Array.Find(Properties, p => p.Name == name) ?? Array.Find(Properties, p => p.StoredName == name);

    public ModelProperty Find(string name) => TryFind(name) ?? throw new RealmException($"{Type.Name} has no property named '{name}'.");

    /// <summary>All types which objects of this type can refer to, including itself.</summary>
    public HashSet<Type> Reachable
    {
        get
        {
            if (reachable != null)
                return reachable;

            var result = new HashSet<Type>();
            visit(Type);
            return reachable = result;

            void visit(Type type)
            {
                if (!result.Add(type)) return;

                foreach (var property in For(type).Properties)
                {
                    if (property.Kind is ValueKind.Link or ValueKind.Embedded)
                        visit(property.ValueType);
                }
            }
        }
    }

    private static ValueKind kindOf(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;

        if (typeof(EmbeddedObject).IsAssignableFrom(type)) return ValueKind.Embedded;
        if (typeof(RealmObjectBase).IsAssignableFrom(type)) return ValueKind.Link;
        if (type == typeof(bool)) return ValueKind.Bool;
        if (type == typeof(byte)) return ValueKind.Byte;
        if (type == typeof(short)) return ValueKind.Short;
        if (type == typeof(int)) return ValueKind.Int;
        if (type == typeof(long)) return ValueKind.Long;
        if (type == typeof(float)) return ValueKind.Float;
        if (type == typeof(double)) return ValueKind.Double;
        if (type == typeof(decimal)) return ValueKind.Decimal;
        if (type == typeof(string)) return ValueKind.String;
        if (type == typeof(Guid)) return ValueKind.Guid;
        if (type == typeof(DateTimeOffset)) return ValueKind.Date;
        if (type == typeof(byte[])) return ValueKind.Binary;

        throw new NotSupportedException($"Properties of type {type} are not supported.");
    }
}

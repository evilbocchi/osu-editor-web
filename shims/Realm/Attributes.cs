namespace Realms;

[AttributeUsage(AttributeTargets.Property)]
public class PrimaryKeyAttribute : Attribute;

[AttributeUsage(AttributeTargets.Property)]
public class IgnoredAttribute : Attribute;

[AttributeUsage(AttributeTargets.Property)]
public class IndexedAttribute : Attribute;

[AttributeUsage(AttributeTargets.Property)]
public class RequiredAttribute : Attribute;

[AttributeUsage(AttributeTargets.Property)]
public class BacklinkAttribute(string property) : Attribute
{
    public string Property { get; } = property;
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Class)]
public class MapToAttribute(string mapping) : Attribute
{
    public string Mapping { get; } = mapping;
}

[AttributeUsage(AttributeTargets.Class)]
public class ExplicitAttribute : Attribute;

/// <summary>Applied by RealmWeaver to each property it has hooked, along with the index used to refer to the property.</summary>
[AttributeUsage(AttributeTargets.Property)]
public class WovenPropertyAttribute(int index) : Attribute
{
    public int Index { get; } = index;
}

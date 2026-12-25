namespace Realms.Schema;

public class RealmSchema
{
    private readonly HashSet<string> names;

    internal RealmSchema(HashSet<string> names)
    {
        this.names = names;
    }

    public int Count => names.Count;

    public bool TryFindObjectSchema(string name, out ObjectSchema? schema)
    {
        schema = names.Contains(name) ? new ObjectSchema(name) : null;
        return schema != null;
    }
}

public class ObjectSchema
{
    public string Name { get; }

    internal ObjectSchema(string name)
    {
        Name = name;
    }

    internal ObjectSchema(ModelType model)
        : this(model.StoredName)
    {
    }
}

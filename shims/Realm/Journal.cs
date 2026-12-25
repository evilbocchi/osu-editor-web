using System.Buffers.Binary;
using System.Dynamic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace Realms;

/// <summary>Applied by RealmWeaver for each model it has processed.</summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public class WovenModelAttribute(Type type) : Attribute
{
    public Type Type { get; } = type;
}

/// <summary>
/// The file which a store is persisted to.
/// </summary>
/// <remarks>
/// Each transaction appends the new state of the objects it changed. Properties are stored by name, so models can change freely between versions.
/// A checksum on every record means that one which was being written when the tab got closed is ignored, leaving things as they were before that transaction.
/// Once most of the file consists of outdated states, it's rewritten.
/// </remarks>
internal sealed class Journal(Store store, string path)
{
    private static readonly byte[] magic = "osuwebdb\u0001"u8.ToArray();

    private enum Op : byte
    {
        DefineType = 1,
        SchemaVersion,
        Put,
        Delete,
    }

    internal sealed record TypeDefinition(string Name, string[] Properties);

    internal readonly record struct StoredRow(TypeDefinition Type, int Offset, int Length);

    /// <summary>What was found in the file.</summary>
    internal sealed class State
    {
        public byte[] Data = [];
        public ulong? SchemaVersion;
        public long LastId;
        public readonly SortedDictionary<long, StoredRow> Rows = new();
        public readonly Dictionary<int, TypeDefinition> Types = new();
    }

    private const int wasteful_minimum = 1 << 20;

    private readonly Dictionary<Type, int> definedTypes = new();
    private int lastType;
    private long length;
    private long liveBytes;

    /// <summary>Whether the file is still the one last written.</summary>
    public bool IsCurrent => new FileInfo(path) is { Exists: true } file && file.Length == length;

    public bool IsWasteful => length > wasteful_minimum && liveBytes < length / 2;

    #region Reading

    public State Load()
    {
        var state = new State();

        if (!File.Exists(path))
            return state;

        byte[] data = state.Data = File.ReadAllBytes(path);

        if (data.Length == 0)
            return state;
        if (!data.AsSpan().StartsWith(magic))
            throw new RealmException("Not a database created by this application.");

        int position = magic.Length;

        while (position + 8 <= data.Length)
        {
            int size = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(position));
            uint checksum = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(position + 4));

            if (size < 0 || position + 8 + (long)size > data.Length || hash(data.AsSpan(position + 8, size)) != checksum)
                break;

            readRecord(state, position + 8, size);
            position += 8 + size;
        }

        if (position < data.Length)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Write);
            stream.SetLength(position);
        }

        length = position;
        lastType = state.Types.Count == 0 ? 0 : state.Types.Keys.Max();
        materialise(state);
        return state;
    }

    private void readRecord(State state, int offset, int size)
    {
        using var reader = new BinaryReader(new MemoryStream(state.Data, offset, size), Encoding.UTF8);

        while (reader.BaseStream.Position < size)
        {
            switch ((Op)reader.ReadByte())
            {
                case Op.DefineType:
                    int number = reader.Read7BitEncodedInt();
                    string name = reader.ReadString();
                    string[] properties = new string[reader.Read7BitEncodedInt()];
                    for (int i = 0; i < properties.Length; i++)
                        properties[i] = reader.ReadString();
                    state.Types[number] = new TypeDefinition(name, properties);
                    break;

                case Op.SchemaVersion:
                    state.SchemaVersion = reader.ReadUInt64();
                    break;

                case Op.Put:
                {
                    var type = state.Types[reader.Read7BitEncodedInt()];
                    long id = reader.Read7BitEncodedInt64();
                    int valueLength = reader.ReadInt32();
                    if (state.Rows.TryGetValue(id, out var previous))
                        liveBytes -= previous.Length;
                    state.Rows[id] = new StoredRow(type, offset + (int)reader.BaseStream.Position, valueLength);
                    liveBytes += valueLength;
                    state.LastId = Math.Max(state.LastId, id);
                    reader.BaseStream.Position += valueLength;
                    break;
                }

                case Op.Delete:
                {
                    if (state.Rows.Remove(reader.Read7BitEncodedInt64(), out var previous))
                        liveBytes -= previous.Length;
                    break;
                }

                default:
                    throw new RealmException("Unrecognised data.");
            }
        }
    }

    private static Dictionary<string, ModelType> findModels()
    {
        return AppDomain.CurrentDomain.GetAssemblies()
                        .SelectMany(a => a.GetCustomAttributes<WovenModelAttribute>())
                        .Select(a => ModelType.For(a.Type))
                        .ToDictionary(m => m.StoredName);
    }

    /// <summary>Creates instances of models for the final state of each row.</summary>
    private void materialise(State state)
    {
        var models = findModels();
        var objects = new Dictionary<long, RealmObjectBase>(state.Rows.Count);

        // Objects can refer to ones which come later, so all of them need to exist first.
        foreach (var (id, row) in state.Rows)
        {
            if (!models.TryGetValue(row.Type.Name, out var model))
                continue;

            var obj = model.Create();
            obj.Id = id;
            objects[id] = obj;
        }

        var mappings = new Dictionary<TypeDefinition, ModelProperty?[]>();

        using var reader = new BinaryReader(new MemoryStream(state.Data), Encoding.UTF8);

        foreach (var (id, obj) in objects)
        {
            reader.BaseStream.Position = state.Rows[id].Offset;
            readProperties(obj, state.Rows[id].Type);
        }

        store.Populate(objects.Values);

        void readProperties(RealmObjectBase obj, TypeDefinition definition)
        {
            var model = ModelType.For(obj.GetType());

            if (!mappings.TryGetValue(definition, out var mapping))
                mappings[definition] = mapping = definition.Properties.Select(name => Array.Find(model.Properties, p => p.StoredName == name)).ToArray();

            // As with the real thing, anything which didn't exist yet gets the default of its type, not what the model would initialise it to.
            foreach (var property in model.Properties)
            {
                if (property.IsBacklink)
                    continue;

                if (property.IsList)
                    obj.RealmWriteField(property.Index, Store.CreateList(obj, property, null));
                else if (!mapping.Contains(property))
                    obj.RealmWriteField(property.Index, defaultOf(property));
            }

            foreach (var property in mapping)
            {
                object? value = readValue(property);

                if (property == null)
                    continue;

                if (property.IsList)
                {
                    if (value is not List<object?> items) continue;

                    var list = (IRealmList)obj.RealmReadField(property.Index)!;

                    foreach (object? item in items)
                    {
                        if (convert(item, property) is { } converted)
                            list.RawInsert(list.Count, converted);
                    }
                }
                else
                    obj.RealmWriteField(property.Index, convert(value, property) ?? defaultOf(property));
            }
        }

        object? readValue(ModelProperty? property)
        {
            var kind = (ValueKind)reader.ReadByte();

            switch (kind)
            {
                case ValueKind.Link:
                    return objects.GetValueOrDefault(reader.Read7BitEncodedInt64());

                case ValueKind.Embedded:
                {
                    var definition = state.Types[reader.Read7BitEncodedInt()];

                    if (property?.Kind == ValueKind.Embedded)
                    {
                        var obj = ModelType.For(property.ValueType).Create();
                        readProperties(obj, definition);
                        return obj;
                    }

                    foreach (string _ in definition.Properties)
                        readValue(null);
                    return null;
                }

                case ValueKind.List:
                {
                    int count = reader.Read7BitEncodedInt();
                    var items = new List<object?>(count);
                    for (int i = 0; i < count; i++)
                        items.Add(readValue(property));
                    return items;
                }

                default:
                    return readPrimitive(reader, kind);
            }
        }
    }

    private static object? defaultOf(ModelProperty property) => property.IsNullable ? null : RuntimeDefaults.Get(property.ValueType);

    private static object? convert(object? value, ModelProperty property)
    {
        if (value == null) return null;

        var target = Nullable.GetUnderlyingType(property.ValueType) ?? property.ValueType;
        if (target.IsInstanceOfType(value)) return value;

        // The type of a property may have been changed. Realm would have left dealing with this to the migration, for which the original value is available.
        try
        {
            return value is IConvertible && typeof(IConvertible).IsAssignableFrom(target) ? Convert.ChangeType(value, target) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static object? readPrimitive(BinaryReader reader, ValueKind kind)
    {
        switch (kind)
        {
            case ValueKind.Null: return null;
            case ValueKind.Bool: return reader.ReadBoolean();
            case ValueKind.Byte: return reader.ReadByte();
            case ValueKind.Short: return reader.ReadInt16();
            case ValueKind.Int: return reader.ReadInt32();
            case ValueKind.Long: return reader.ReadInt64();
            case ValueKind.Float: return reader.ReadSingle();
            case ValueKind.Double: return reader.ReadDouble();
            case ValueKind.Decimal: return reader.ReadDecimal();
            case ValueKind.String: return reader.ReadString();
            case ValueKind.Binary: return reader.ReadBytes(reader.Read7BitEncodedInt());

            case ValueKind.Guid:
                Span<byte> guid = stackalloc byte[16];
                reader.BaseStream.ReadExactly(guid);
                return new Guid(guid);

            case ValueKind.Date:
                // As with the real thing, the offset is not retained.
                return new DateTimeOffset(reader.ReadInt64(), TimeSpan.Zero);

            default:
                throw new RealmException($"Unrecognised value kind {kind}.");
        }
    }

    /// <summary>Reads objects as they were stored, for migrations.</summary>
    internal static IEnumerable<OldObject> ReadOld(State state, string typeName)
    {
        using var reader = new BinaryReader(new MemoryStream(state.Data), Encoding.UTF8);

        foreach (var row in state.Rows.Values)
        {
            if (row.Type.Name != typeName) continue;

            reader.BaseStream.Position = row.Offset;
            yield return readObject(row.Type);
        }

        OldObject readObject(TypeDefinition type)
        {
            var result = new OldObject();
            foreach (string property in type.Properties)
                result.Values[property] = readValue();
            return result;
        }

        object? readValue()
        {
            var kind = (ValueKind)reader.ReadByte();

            switch (kind)
            {
                case ValueKind.Link:
                    // Following links is not supported, but their presence can be checked.
                    return new OldObject { Values = { ["Id"] = reader.Read7BitEncodedInt64() } };

                case ValueKind.Embedded:
                    return readObject(state.Types[reader.Read7BitEncodedInt()]);

                case ValueKind.List:
                    var items = new List<object?>();
                    for (int i = reader.Read7BitEncodedInt(); i > 0; i--)
                        items.Add(readValue());
                    return items;

                default:
                    object? value = readPrimitive(reader, kind);
                    // All integers are exposed as long by the dynamic API.
                    return value is byte or short or int ? Convert.ToInt64(value) : value;
            }
        }
    }

    #endregion

    #region Writing

    public void Append(IEnumerable<RealmObjectBase> changed, IEnumerable<RealmObjectBase> removed)
    {
        using var record = new MemoryStream();
        using var writer = new BinaryWriter(record, Encoding.UTF8);

        foreach (var obj in removed)
        {
            writer.Write((byte)Op.Delete);
            writer.Write7BitEncodedInt64(obj.Id);
        }

        foreach (var obj in changed)
            put(writer, obj);

        using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
        writeRecord(stream, record);
        length = stream.Length;
    }

    public void Rewrite()
    {
        string temporary = path + ".tmp";

        definedTypes.Clear();
        lastType = 0;
        liveBytes = 0;

        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write))
        {
            stream.Write(magic);

            using var record = new MemoryStream();
            using var writer = new BinaryWriter(record, Encoding.UTF8);

            writer.Write((byte)Op.SchemaVersion);
            writer.Write(store.SchemaVersion);

            foreach (var obj in store.Tables.Values.SelectMany(t => t.Rows).OfType<RealmObjectBase>().OrderBy(o => o.Id))
            {
                put(writer, obj);

                if (record.Length > wasteful_minimum)
                {
                    writeRecord(stream, record);
                    record.SetLength(0);
                }
            }

            writeRecord(stream, record);
            length = stream.Length;
        }

        File.Move(temporary, path, true);
    }

    private static void writeRecord(Stream stream, MemoryStream record)
    {
        if (record.Length == 0) return;

        var data = record.GetBuffer().AsSpan(0, (int)record.Length);
        byte[] combined = new byte[8 + data.Length];
        BinaryPrimitives.WriteInt32LittleEndian(combined, data.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(combined.AsSpan(4), hash(data));
        data.CopyTo(combined.AsSpan(8));
        stream.Write(combined);
    }

    private void put(BinaryWriter writer, RealmObjectBase obj)
    {
        var model = ModelType.For(obj.GetType());
        int type = define(writer, model);

        writer.Write((byte)Op.Put);
        writer.Write7BitEncodedInt(type);
        writer.Write7BitEncodedInt64(obj.Id);
        writer.Write(0);

        int start = (int)writer.BaseStream.Position;
        writeProperties(writer, obj, model);
        int size = (int)writer.BaseStream.Position - start;

        writer.BaseStream.Position = start - sizeof(int);
        writer.Write(size);
        writer.BaseStream.Position = start + size;
        liveBytes += size;
    }

    private int define(BinaryWriter writer, ModelType model)
    {
        if (definedTypes.TryGetValue(model.Type, out int number))
            return number;

        foreach (var property in model.Properties)
        {
            if (property.Kind == ValueKind.Embedded && !property.IsBacklink)
                define(writer, ModelType.For(property.ValueType));
        }

        definedTypes[model.Type] = number = ++lastType;

        writer.Write((byte)Op.DefineType);
        writer.Write7BitEncodedInt(number);
        writer.Write(model.StoredName);
        var stored = model.Properties.Where(p => !p.IsBacklink).ToArray();
        writer.Write7BitEncodedInt(stored.Length);
        foreach (var property in stored)
            writer.Write(property.StoredName);

        return number;
    }

    private void writeProperties(BinaryWriter writer, RealmObjectBase obj, ModelType model)
    {
        foreach (var property in model.Properties)
        {
            if (property.IsBacklink) continue;

            object? value = obj.RealmReadField(property.Index);

            if (property.IsList)
            {
                var list = (IRealmList)value!;
                writer.Write((byte)ValueKind.List);
                writer.Write7BitEncodedInt(list.Count);
                for (int i = 0; i < list.Count; i++)
                    writeValue(writer, property.Kind, list[i]);
            }
            else
                writeValue(writer, property.Kind, value);
        }
    }

    private void writeValue(BinaryWriter writer, ValueKind kind, object? value)
    {
        if (value == null)
        {
            writer.Write((byte)ValueKind.Null);
            return;
        }

        writer.Write((byte)kind);

        switch (kind)
        {
            case ValueKind.Bool:
                writer.Write((bool)value);
                break;

            case ValueKind.Byte:
                writer.Write((byte)value);
                break;

            case ValueKind.Short:
                writer.Write((short)value);
                break;

            case ValueKind.Int:
                writer.Write((int)value);
                break;

            case ValueKind.Long:
                writer.Write((long)value);
                break;

            case ValueKind.Float:
                writer.Write((float)value);
                break;

            case ValueKind.Double:
                writer.Write((double)value);
                break;

            case ValueKind.Decimal:
                writer.Write((decimal)value);
                break;

            case ValueKind.String:
                writer.Write((string)value);
                break;

            case ValueKind.Guid:
                writer.Write(((Guid)value).ToByteArray());
                break;

            case ValueKind.Date:
                writer.Write(((DateTimeOffset)value).UtcTicks);
                break;

            case ValueKind.Binary:
                writer.Write7BitEncodedInt(((byte[])value).Length);
                writer.Write((byte[])value);
                break;

            case ValueKind.Link:
                writer.Write7BitEncodedInt64(((RealmObjectBase)value).Id);
                break;

            case ValueKind.Embedded:
                var embedded = (RealmObjectBase)value;
                var model = ModelType.For(embedded.GetType());
                writer.Write7BitEncodedInt(definedTypes[model.Type]);
                writeProperties(writer, embedded, model);
                break;
        }
    }

    private static uint hash(ReadOnlySpan<byte> data)
    {
        // FNV-1a over words, as this only needs to tell whether a write was completed.
        uint result = 2166136261;
        var words = MemoryMarshal.Cast<byte, uint>(data);
        foreach (uint word in words)
            result = (result ^ word) * 16777619;
        foreach (byte value in data[(words.Length * 4)..])
            result = (result ^ value) * 16777619;
        return result;
    }

    #endregion
}

internal static class RuntimeDefaults
{
    private static readonly Dictionary<Type, object> cache = new();

    public static object Get(Type type) => cache.TryGetValue(type, out object? value) ? value : cache[type] = Activator.CreateInstance(type)!;
}

/// <summary>An object as it was before a migration.</summary>
internal sealed class OldObject : DynamicObject, IRealmObject
{
    public Dictionary<string, object?> Values { get; } = new();

    public override bool TryGetMember(GetMemberBinder binder, out object? result) => Values.TryGetValue(binder.Name, out result);

    public bool IsManaged => true;
    public bool IsValid => true;
    public bool IsFrozen => true;
    public Realm? Realm => null;
    public int BacklinksCount => 0;
}

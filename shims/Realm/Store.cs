using System.Collections;
using System.Reflection;

namespace Realms;

/// <summary>All objects of one type.</summary>
internal sealed class Table(ModelType model)
{
    public readonly ModelType Model = model;

    /// <summary>In order of being added. Removed objects leave a null behind until there are too many of them.</summary>
    public List<RealmObjectBase?> Rows = new();

    public readonly Dictionary<object, RealmObjectBase> ByPrimaryKey = new();
    private int removed;

    public int Count => Rows.Count - removed;

    public void Add(RealmObjectBase obj)
    {
        obj.RowIndex = Rows.Count;
        Rows.Add(obj);

        if (Model.PrimaryKey != null)
            ByPrimaryKey.Add(obj.RealmReadField(Model.PrimaryKey.Index)!, obj);
    }

    public void Remove(RealmObjectBase obj)
    {
        Rows[obj.RowIndex] = null;
        removed++;

        if (Model.PrimaryKey != null)
            ByPrimaryKey.Remove(obj.RealmReadField(Model.PrimaryKey.Index)!);
    }

    public void Restore(RealmObjectBase obj)
    {
        Rows[obj.RowIndex] = obj;
        removed--;

        if (Model.PrimaryKey != null)
            ByPrimaryKey.Add(obj.RealmReadField(Model.PrimaryKey.Index)!, obj);
    }

    /// <summary>Must not be called while indices could still be needed for a rollback.</summary>
    public void Trim()
    {
        if (removed < 64 || removed < Rows.Count / 2)
            return;

        Rows = Rows.Where(r => r != null).ToList();
        removed = 0;
        for (int i = 0; i < Rows.Count; i++)
            Rows[i]!.RowIndex = i;
    }
}

/// <summary>
/// The contents of a database file.
/// </summary>
/// <remarks>
/// Each stored object exists once, as a regular instance of its class, and is shared between all <see cref="Realm"/> instances. This works because there
/// is only one thread: a transaction always runs to completion before anything else gets to see its result. Changes to objects are intercepted by code which
/// RealmWeaver adds to property setters, to verify that there's a transaction, make it possible to roll back, and know what needs writing to disk and who to notify.
/// </remarks>
internal sealed class Store
{
    private static readonly Dictionary<string, Store> open = new();

    /// <summary>How many links to follow from an object in a collection to consider it modified. Same as for the real thing.</summary>
    private const int modification_depth = 4;

    public readonly string Path;
    public readonly Realm SharedRealm;

    public ulong SchemaVersion { get; private set; }

    /// <summary>Incremented whenever anything changes.</summary>
    public int Version { get; private set; }

    public readonly Dictionary<Type, Table> Tables = new();
    public readonly List<Subscription> Subscriptions = new();

    private readonly Journal journal;
    private readonly Stack<int> savepoints = new();
    private readonly List<Action> undo = new();
    private readonly HashSet<RealmObjectBase> dirty = new(ReferenceEqualityComparer.Instance);
    private readonly List<RealmObjectBase> removed = new();
    private readonly HashSet<(RealmObjectBase obj, int property)> changedProperties = new();
    private long lastId;

    public bool InTransaction => savepoints.Count > 0;

    private Store(RealmConfiguration config)
    {
        Path = config.DatabasePath;
        SharedRealm = new Realm(this, config);
        journal = new Journal(this, Path);

        var state = journal.Load();
        lastId = state.LastId;
        SchemaVersion = state.SchemaVersion ?? config.SchemaVersion;

        if (SchemaVersion > config.SchemaVersion)
            throw new RealmException($"Provided schema version {config.SchemaVersion} is less than last set version {SchemaVersion}.");

        if (SchemaVersion < config.SchemaVersion)
        {
            ulong previous = SchemaVersion;
            SchemaVersion = config.SchemaVersion;

            using (var transaction = SharedRealm.BeginWrite())
            {
                config.MigrationCallback?.Invoke(new Migration(SharedRealm, new OldRealm(state)), previous);
                transaction.Commit();
            }

            journal.Rewrite();
        }
        else if (state.SchemaVersion == null || journal.IsWasteful)
            journal.Rewrite();
    }

    public static Store Get(RealmConfiguration config)
    {
        lock (open)
        {
            if (open.TryGetValue(config.DatabasePath, out var existing))
            {
                // The file may have been deleted or replaced to start over with a different one.
                if (existing.journal.IsCurrent)
                    return existing;

                open.Remove(config.DatabasePath);
            }

            return open[config.DatabasePath] = new Store(config);
        }
    }

    /// <summary>Drops the cached contents of a file, so that they are read again next time.</summary>
    internal static void Forget(string path)
    {
        lock (open)
            open.Remove(path);
    }

    public Table TableFor(Type type)
    {
        if (!Tables.TryGetValue(type, out var table))
            Tables[type] = table = new Table(ModelType.For(type));
        return table;
    }

    public void Compact() => journal.Rewrite();

    #region Transactions

    /// <summary>
    /// Transactions can be nested, unlike in the real thing: if something waits within a transaction, other work gets to run in the meantime.
    /// </summary>
    public int Begin()
    {
        savepoints.Push(undo.Count);
        return savepoints.Count;
    }

    public void Commit(int level)
    {
        checkLevel(level);
        savepoints.Pop();
        if (InTransaction)
            return;

        undo.Clear();

        if (dirty.Count == 0 && removed.Count == 0)
        {
            changedProperties.Clear();
            return;
        }

        removed.RemoveAll(o => o.Id == 0);
        journal.Append(dirty.Where(o => o.IsValid), removed);

        var modified = propagateModifications(dirty.Concat(changedProperties.Select(c => c.obj)));
        var affected = dirty.Concat(removed).Select(o => o.GetType()).ToHashSet();

        foreach (var subscription in Subscriptions)
            subscription.NotifyCommitted(affected, modified);

        var properties = changedProperties.ToArray();

        dirty.Clear();
        removed.Clear();
        changedProperties.Clear();

        foreach (var table in Tables.Values)
            table.Trim();

        foreach (var (obj, property) in properties)
        {
            if (obj.IsValid)
                obj.RaisePropertyChanged(property);
        }
    }

    public void Rollback(int level)
    {
        checkLevel(level);
        int target = savepoints.Pop();

        for (int i = undo.Count - 1; i >= target; i--)
            undo[i]();
        undo.RemoveRange(target, undo.Count - target);
        Version++;

        if (!InTransaction)
        {
            dirty.Clear();
            removed.Clear();
            changedProperties.Clear();
        }
    }

    private void checkLevel(int level)
    {
        if (savepoints.Count != level)
            throw new RealmInvalidTransactionException("Transactions must be completed in the reverse order of being started.");
    }

    private void requireTransaction()
    {
        if (!InTransaction)
            throw new RealmInvalidTransactionException("Attempting to modify object outside of a write transaction - call BeginWrite on an Realm instance first.");
    }

    private void markDirty(RealmObjectBase obj)
    {
        Version++;
        while (obj.Parent != null)
            obj = obj.Parent;
        dirty.Add(obj);
    }

    private static HashSet<RealmObjectBase> propagateModifications(IEnumerable<RealmObjectBase> sources)
    {
        var result = new HashSet<RealmObjectBase>(sources, ReferenceEqualityComparer.Instance);
        var current = result.ToList();

        for (int depth = 0; depth < modification_depth && current.Count > 0; depth++)
        {
            var next = new List<RealmObjectBase>();

            foreach (var obj in current)
            {
                if (obj.Incoming == null) continue;

                foreach (var link in obj.Incoming.Keys)
                {
                    if (result.Add(link.Source))
                        next.Add(link.Source);
                }
            }

            current = next;
        }

        return result;
    }

    #endregion

    #region Adding and removing objects

    public RealmObjectBase? Find(Type type, object key) => TableFor(type).ByPrimaryKey.GetValueOrDefault(key);

    public RealmObjectBase Add(RealmObjectBase obj, bool update)
    {
        requireTransaction();

        if (obj is EmbeddedObject)
            throw new RealmException("Embedded objects can't be added directly.");

        if (obj.Store == this && obj.IsValid)
            return obj;

        if (obj.Store != null)
            throw new RealmObjectManagedByAnotherRealmException("Cannot start to manage an object with a realm when it's already managed by another realm or has been removed.");

        var table = TableFor(obj.GetType());

        if (table.Model.PrimaryKey is { } key)
        {
            object keyValue = obj.RealmReadField(key.Index) ?? throw new RealmException($"The primary key of {obj.GetType().Name} can't be null.");

            if (table.ByPrimaryKey.TryGetValue(keyValue, out var existing))
            {
                if (!update)
                    throw new RealmDuplicatePrimaryKeyValueException($"Attempting to create an object of type '{table.Model.StoredName}' with an existing primary key value '{keyValue}'.");

                copyOnto(obj, existing, table.Model);
                return existing;
            }
        }

        manage(obj);
        obj.Id = ++lastId;
        table.Add(obj);
        markDirty(obj);

        undo.Add(() =>
        {
            table.Remove(obj);
            dirty.Remove(obj);
            obj.Id = 0;
            unmanage(obj);
        });

        adoptValues(obj, table.Model, update);
        return obj;
    }

    private void manage(RealmObjectBase obj) => obj.Store = this;

    private static void unmanage(RealmObjectBase obj)
    {
        obj.Store = null;
        obj.Parent = null;
    }

    /// <summary>Takes over everything an object refers to on it becoming managed.</summary>
    private void adoptValues(RealmObjectBase obj, ModelType model, bool update)
    {
        foreach (var property in model.Properties)
        {
            if (property.IsBacklink) continue;

            if (property.IsList)
            {
                var original = obj.RealmReadField(property.Index);
                var list = original as IRealmList;

                if (list == null)
                {
                    // Models may assign regular lists in their constructor.
                    list = CreateList(obj, property, original);
                    obj.RealmWriteField(property.Index, list);
                }

                if (!property.HoldsObjects) continue;

                for (int i = 0; i < list.Count; i++)
                {
                    object value = list[i] ?? throw new RealmException($"{property.Name} can't contain null.");
                    var adopted = adopt(obj, property, (RealmObjectBase)value, update);

                    if (!ReferenceEquals(adopted, value))
                    {
                        int index = i;
                        list.RawSet(index, adopted);
                        undo.Add(() => list.RawSet(index, value));
                    }
                }
            }
            else if (property.HoldsObjects && obj.RealmReadField(property.Index) is RealmObjectBase value)
            {
                var adopted = adopt(obj, property, value, update);

                if (!ReferenceEquals(adopted, value))
                {
                    obj.RealmWriteField(property.Index, adopted);
                    undo.Add(() => obj.RealmWriteField(property.Index, value));
                }
            }
        }
    }

    internal static IRealmList CreateList(RealmObjectBase owner, ModelProperty property, object? initial)
        => (IRealmList)Activator.CreateInstance(typeof(RealmList<>).MakeGenericType(property.ValueType), owner, property.Index, initial)!;

    /// <summary>Makes a value part of the store if it isn't yet, and registers the link to it.</summary>
    private RealmObjectBase adopt(RealmObjectBase owner, ModelProperty property, RealmObjectBase value, bool update)
    {
        if (property.Kind == ValueKind.Embedded)
        {
            if (value.Store != null)
                throw new RealmObjectManagedByAnotherRealmException("Can't link to an embedded object that is already managed.");

            manage(value);
            value.Parent = owner;
            undo.Add(() => unmanage(value));
            adoptValues(value, ModelType.For(value.GetType()), update);
        }
        else
        {
            if (value.Store == this && !value.IsValid)
                throw new RealmInvalidObjectException("Can't link to an object which has been removed.");

            value = Add(value, update);
        }

        addLink(value, owner, property.Index);
        return value;
    }

    private void addLink(RealmObjectBase target, RealmObjectBase source, int property)
    {
        changeLink(target, source, property, 1);
        undo.Add(() => changeLink(target, source, property, -1));
    }

    private void removeLink(RealmObjectBase target, RealmObjectBase source, int property)
    {
        changeLink(target, source, property, -1);
        undo.Add(() => changeLink(target, source, property, 1));
    }

    private static void changeLink(RealmObjectBase target, RealmObjectBase source, int property, int change)
    {
        var link = new RealmObjectBase.Link(source, property);
        var incoming = target.Incoming ??= new();
        int count = incoming.GetValueOrDefault(link) + change;
        if (count == 0)
            incoming.Remove(link);
        else
            incoming[link] = count;
    }

    /// <summary>Overwrites an existing object with the values of another having the same primary key.</summary>
    private void copyOnto(RealmObjectBase source, RealmObjectBase target, ModelType model)
    {
        foreach (var property in model.Properties)
        {
            if (property.IsBacklink || property.IsPrimaryKey) continue;

            object? value = source.RealmReadField(property.Index);

            if (property.IsList)
            {
                var list = (IRealmList)target.RealmReadField(property.Index)!;

                for (int i = list.Count - 1; i >= 0; i--)
                    ListRemoveAt(target, property.Index, list, i);

                foreach (object? item in (IEnumerable?)value ?? Array.Empty<object>())
                    ListInsert(target, property.Index, list, list.Count, item, true);
            }
            else if (!Equals(target.RealmReadField(property.Index), value))
                SetProperty(target, property.Index, target.RealmReadField(property.Index), value, true);
        }
    }

    public void Remove(RealmObjectBase obj)
    {
        requireTransaction();

        if (obj.Store != this || !obj.IsValid)
            throw new ArgumentException("Object is not managed by this realm or has already been removed.", nameof(obj));

        if (obj.Parent != null)
        {
            var link = obj.Incoming!.Keys.Single();
            detachFrom(link, obj);
            return;
        }

        foreach (var link in obj.Incoming?.Keys.ToArray() ?? [])
            detachFrom(link, obj);

        releaseValues(obj);

        var table = TableFor(obj.GetType());
        table.Remove(obj);
        obj.IsValid = false;

        bool wasDirty = dirty.Remove(obj);
        removed.Add(obj);
        Version++;

        undo.Add(() =>
        {
            removed.Remove(obj);
            if (wasDirty)
                dirty.Add(obj);
            obj.IsValid = true;
            table.Restore(obj);
        });
    }

    /// <summary>Clears a reference to an object being removed.</summary>
    private void detachFrom(RealmObjectBase.Link link, RealmObjectBase obj)
    {
        var property = ModelType.For(link.Source.GetType()).Properties[link.Property];

        if (property.IsList)
        {
            var list = (IRealmList)link.Source.RealmReadField(link.Property)!;
            for (int index; (index = list.IndexOfReference(obj)) >= 0;)
                ListRemoveAt(link.Source, link.Property, list, index);
        }
        else
            SetProperty(link.Source, link.Property, obj, null);
    }

    /// <summary>
    /// Removes the links from an object which is itself being removed, along with anything embedded in it.
    /// Its values remain readable, because it may be part of a frozen collection.
    /// </summary>
    private void releaseValues(RealmObjectBase obj)
    {
        foreach (var property in ModelType.For(obj.GetType()).Properties)
        {
            if (!property.HoldsObjects) continue;

            object? value = obj.RealmReadField(property.Index);

            if (property.IsList)
            {
                foreach (RealmObjectBase item in (IRealmList)value!)
                    release(obj, property, item);
            }
            else if (value != null)
                release(obj, property, (RealmObjectBase)value);
        }
    }

    private void release(RealmObjectBase owner, ModelProperty property, RealmObjectBase value)
    {
        removeLink(value, owner, property.Index);

        if (property.Kind == ValueKind.Embedded)
        {
            releaseValues(value);
            value.IsValid = false;
            undo.Add(() => value.IsValid = true);
        }
    }

    #endregion

    #region Changing objects

    public void SetProperty(RealmObjectBase obj, int index, object? oldValue, object? newValue, bool update = false)
    {
        requireTransaction();

        if (!obj.IsValid)
            throw new RealmInvalidObjectException("This object has been removed.");

        var property = ModelType.For(obj.GetType()).Properties[index];

        if (property.IsPrimaryKey)
            throw new InvalidOperationException("Primary key cannot be changed after an object is managed.");

        if (property.HoldsObjects)
        {
            if (oldValue != null)
                release(obj, property, (RealmObjectBase)oldValue);
            if (newValue != null)
                newValue = adopt(obj, property, (RealmObjectBase)newValue, update);
        }

        obj.RealmWriteField(index, newValue);
        undo.Add(() => obj.RealmWriteField(index, oldValue));

        changedProperties.Add((obj, index));
        markDirty(obj);
    }

    public void ListInsert(RealmObjectBase owner, int index, IRealmList list, int position, object? value, bool update = false)
    {
        requireTransaction();

        var property = ModelType.For(owner.GetType()).Properties[index];
        if (property.HoldsObjects)
            value = adopt(owner, property, (RealmObjectBase?)value ?? throw new ArgumentNullException(nameof(value)), update);

        list.RawInsert(position, value);
        undo.Add(() => list.RawRemoveAt(position));
        changedProperties.Add((owner, index));
        markDirty(owner);
    }

    public void ListRemoveAt(RealmObjectBase owner, int index, IRealmList list, int position)
    {
        requireTransaction();

        var property = ModelType.For(owner.GetType()).Properties[index];
        object? value = list[position];

        list.RawRemoveAt(position);
        undo.Add(() => list.RawInsert(position, value));

        if (property.HoldsObjects)
            release(owner, property, (RealmObjectBase)value!);

        changedProperties.Add((owner, index));
        markDirty(owner);
    }

    public void ListSet(RealmObjectBase owner, int index, IRealmList list, int position, object? value)
    {
        ListRemoveAt(owner, index, list, position);
        ListInsert(owner, index, list, position, value);
    }

    #endregion

    #region Loading

    /// <summary>Puts objects read from disk in place, once all of them exist.</summary>
    internal void Populate(IEnumerable<RealmObjectBase> objects)
    {
        foreach (var obj in objects)
        {
            TableFor(obj.GetType()).Add(obj);
            populate(obj);
        }
    }

    private void populate(RealmObjectBase obj)
    {
        obj.Store = this;

        foreach (var property in ModelType.For(obj.GetType()).Properties)
        {
            if (!property.HoldsObjects) continue;

            object? value = obj.RealmReadField(property.Index);

            if (property.IsList)
            {
                foreach (RealmObjectBase item in (IRealmList)value!)
                    link(item);
            }
            else if (value != null)
                link((RealmObjectBase)value);

            void link(RealmObjectBase target)
            {
                changeLink(target, obj, property.Index, 1);

                if (property.Kind == ValueKind.Embedded)
                {
                    target.Parent = obj;
                    populate(target);
                }
            }
        }
    }

    #endregion
}

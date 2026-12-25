using System.ComponentModel;
using System.Runtime.Serialization;
using Realms.Schema;

namespace Realms;

public interface IRealmObjectBase
{
    bool IsManaged { get; }
    bool IsValid { get; }
    bool IsFrozen { get; }
    Realm? Realm { get; }
    int BacklinksCount { get; }
}

public interface IRealmObject : IRealmObjectBase;

public interface IEmbeddedObject : IRealmObjectBase;

public abstract class RealmObject : RealmObjectBase, IRealmObject;

public abstract class EmbeddedObject : RealmObjectBase, IEmbeddedObject;

public abstract class RealmObjectBase : IRealmObjectBase, INotifyPropertyChanged
{
    internal Store? Store;

    /// <summary>Row number unique among all objects of the store. Embedded objects don't have one.</summary>
    internal long Id;

    /// <summary>The index of this object in <see cref="Table.Rows"/>.</summary>
    internal int RowIndex;

    /// <summary>For embedded objects, what they are part of.</summary>
    internal RealmObjectBase? Parent;

    /// <summary>Counts of references to this object by source and property.</summary>
    internal Dictionary<Link, int>? Incoming;

    private List<(PropertyChangedEventHandler handler, SynchronizationContext? context)>? propertyChanged;

    internal readonly record struct Link(RealmObjectBase Source, int Property)
    {
        public bool Equals(Link other) => ReferenceEquals(Source, other.Source) && Property == other.Property;
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Source) * 31 + Property;
    }

    [IgnoreDataMember]
    public bool IsManaged => Store != null;

    [IgnoreDataMember]
    public bool IsValid { get; internal set; } = true;

    [IgnoreDataMember]
    public bool IsFrozen => false;

    [IgnoreDataMember]
    public Realm? Realm => Store?.SharedRealm;

    [IgnoreDataMember]
    public ObjectSchema? ObjectSchema => Store == null ? null : new ObjectSchema(ModelType.For(GetType()));

    [IgnoreDataMember]
    public int BacklinksCount => Incoming?.Values.Sum() ?? 0;

    [IgnoreDataMember]
    public DynamicObjectApi DynamicApi => new DynamicObjectApi(this);

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add
        {
            if (value != null)
                (propertyChanged ??= new()).Add((value, SynchronizationContext.Current));
        }
        remove
        {
            int index = propertyChanged?.FindLastIndex(p => p.handler == value) ?? -1;
            if (index >= 0)
                propertyChanged!.RemoveAt(index);
        }
    }

    protected virtual void OnPropertyChanged(string? propertyName)
    {
    }

    internal void RaisePropertyChanged(int index)
    {
        string name = ModelType.For(GetType()).Properties[index].Name;
        OnPropertyChanged(name);

        if (propertyChanged == null)
            return;

        var args = new PropertyChangedEventArgs(name);

        foreach (var entry in propertyChanged.ToArray())
        {
            if (entry.context == null)
                entry.handler(this, args);
            else
            {
                entry.context.Post(_ =>
                {
                    if (propertyChanged.Contains(entry))
                        entry.handler(this, args);
                }, null);
            }
        }
    }

    #region Called from or implemented by code added to models by RealmWeaver

    [EditorBrowsable(EditorBrowsableState.Never)]
    protected void RealmSet<T>(int index, ref T field, T value)
    {
        if (Store == null)
        {
            field = value;
            if (propertyChanged != null)
                RaisePropertyChanged(index);
            return;
        }

        if (!EqualityComparer<T>.Default.Equals(field, value) || (value is RealmObjectBase && !ReferenceEquals(field, value)))
            Store.SetProperty(this, index, field, value);
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    protected IList<T> RealmGetList<T>(int index, ref IList<T>? field) => field ??= new RealmList<T>(this, index);

    [EditorBrowsable(EditorBrowsableState.Never)]
    protected IQueryable<T> RealmGetBacklinks<T>(int index) where T : RealmObjectBase
        => Store == null ? Enumerable.Empty<T>().AsQueryable() : new Results<T>(new BacklinkSource(Store, this, ModelType.For(GetType()).Properties[index]));

    [EditorBrowsable(EditorBrowsableState.Never)]
    protected internal virtual object? RealmReadField(int index) => throw notWoven();

    [EditorBrowsable(EditorBrowsableState.Never)]
    protected internal virtual void RealmWriteField(int index, object? value) => throw notWoven();

    [EditorBrowsable(EditorBrowsableState.Never)]
    protected internal virtual RealmObjectBase RealmCreateNew() => throw notWoven();

    private Exception notWoven() => new InvalidOperationException($"{GetType()} has not been processed by RealmWeaver.");

    #endregion
}

/// <summary>Access to properties by name.</summary>
public readonly struct DynamicObjectApi(RealmObjectBase target)
{
    public T Get<T>(string name) => (T)target.RealmReadField(ModelType.For(target.GetType()).Find(name).Index)!;
    public void Set<T>(string name, T value) => target.GetType().GetProperty(ModelType.For(target.GetType()).Find(name).Name)!.SetValue(target, value);
}

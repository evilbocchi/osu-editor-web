using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using Realms.Schema;

namespace Realms;

internal interface IRealmList : IList
{
    /// <summary>Changes contents without tracking.</summary>
    void RawInsert(int index, object? value);

    void RawRemoveAt(int index);
    void RawSet(int index, object? value);
    int IndexOfReference(object value);
}

/// <summary>A list property. Behaves like a plain list for as long as its owner isn't managed.</summary>
internal sealed class RealmList<T>(RealmObjectBase owner, int property, IEnumerable<T>? initial = null) : IList<T>, IRealmList, IRealmCollection<T>
{
    private readonly List<T> items = initial == null ? new() : new(initial);

    private Store? store => owner.Store;

    public int Count => items.Count;
    public bool IsReadOnly => false;

    public T this[int index]
    {
        get => items[index];
        set
        {
            if (store == null)
                items[index] = value;
            else
                store.ListSet(owner, property, this, index, value);
        }
    }

    public void Add(T item) => Insert(items.Count, item);

    public void Insert(int index, T item)
    {
        if (store == null)
            items.Insert(index, item);
        else
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)index, (uint)items.Count);
            store.ListInsert(owner, property, this, index, item);
        }
    }

    public void RemoveAt(int index)
    {
        if (store == null)
            items.RemoveAt(index);
        else
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)items.Count);
            store.ListRemoveAt(owner, property, this, index);
        }
    }

    public void Clear()
    {
        if (store == null)
            items.Clear();
        else
        {
            for (int i = items.Count - 1; i >= 0; i--)
                RemoveAt(i);
        }
    }

    public bool Remove(T item)
    {
        int index = IndexOf(item);
        if (index < 0) return false;

        RemoveAt(index);
        return true;
    }

    // Managed objects are compared by identity, while others are subject to the equality defined by the model.
    public int IndexOf(T item) => store != null && item is RealmObjectBase ? IndexOfReference(item) : items.IndexOf(item);

    public int IndexOfReference(object value)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (ReferenceEquals(items[i], value))
                return i;
        }

        return -1;
    }

    public bool Contains(T item) => IndexOf(item) >= 0;
    public void CopyTo(T[] array, int arrayIndex) => items.CopyTo(array, arrayIndex);

    public IEnumerator<T> GetEnumerator()
    {
        // Real collections can be modified while they're iterated in a transaction.
        return store?.InTransaction == true ? ((IEnumerable<T>)items.ToArray()).GetEnumerator() : items.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    #region Untracked access

    public void RawInsert(int index, object? value) => items.Insert(index, (T)value!);
    public void RawRemoveAt(int index) => items.RemoveAt(index);
    public void RawSet(int index, object? value) => items[index] = (T)value!;

    #endregion

    #region IRealmCollection

    public int IndexOf(object? item) => item is T typed ? IndexOf(typed) : -1;
    public bool Contains(object? item) => IndexOf(item) >= 0;
    public bool IsValid => owner.IsValid;
    public bool IsFrozen => false;
    public Realm Realm => owner.Realm!;
    public ObjectSchema? ObjectSchema => typeof(RealmObjectBase).IsAssignableFrom(typeof(T)) ? new ObjectSchema(ModelType.For(typeof(T))) : null;
    public IRealmCollection<T> Freeze() => new Results<T>(new FrozenSource<T>(items.ToArray()));

    public IDisposable SubscribeForNotifications(NotificationCallbackDelegate<T> callback, KeyPathsCollection? keyPathCollection = null)
    {
        if (store == null)
            throw new InvalidOperationException("Can't subscribe to changes of unmanaged objects.");

        return new Results<T>(new ListSource<T>(store, items, owner.GetType())).SubscribeForNotifications(callback, keyPathCollection);
    }

    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => throw new NotSupportedException();
        remove => throw new NotSupportedException();
    }

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => throw new NotSupportedException();
        remove => throw new NotSupportedException();
    }

    #endregion

    #region IList

    object? IList.this[int index]
    {
        get => this[index];
        set => this[index] = (T)value!;
    }

    int IList.Add(object? value)
    {
        Add((T)value!);
        return Count - 1;
    }

    void IList.Insert(int index, object? value) => Insert(index, (T)value!);
    void IList.Remove(object? value) => Remove((T)value!);
    void ICollection.CopyTo(Array array, int index) => ((ICollection)items).CopyTo(array, index);
    bool IList.IsFixedSize => false;
    bool ICollection.IsSynchronized => false;
    object ICollection.SyncRoot => this;

    #endregion
}

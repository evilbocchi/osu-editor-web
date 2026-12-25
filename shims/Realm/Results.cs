using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Realms.Schema;

namespace Realms;

public delegate void NotificationCallbackDelegate<in T>(IRealmCollection<T> sender, ChangeSet? changes);

public interface IRealmCollection<out T> : IReadOnlyList<T>, INotifyCollectionChanged, INotifyPropertyChanged
{
    int IndexOf(object? item);
    bool Contains(object? item);
    bool IsValid { get; }
    bool IsFrozen { get; }
    Realm Realm { get; }
    ObjectSchema? ObjectSchema { get; }
    IRealmCollection<T> Freeze();
    IDisposable SubscribeForNotifications(NotificationCallbackDelegate<T> callback, KeyPathsCollection? keyPathCollection = null);
}

public class KeyPathsCollection;

public class ChangeSet
{
    public int[] InsertedIndices { get; }
    public int[] ModifiedIndices { get; }
    public int[] NewModifiedIndices { get; }
    public int[] DeletedIndices { get; }
    public Move[] Moves { get; }
    public bool IsCleared { get; }

    internal ChangeSet(int[] inserted, int[] modified, int[] newModified, int[] deleted, Move[] moves, bool isCleared)
    {
        InsertedIndices = inserted;
        ModifiedIndices = modified;
        NewModifiedIndices = newModified;
        DeletedIndices = deleted;
        Moves = moves;
        IsCleared = isCleared;
    }

    public readonly struct Move(int from, int to)
    {
        public int From { get; } = from;
        public int To { get; } = to;
    }
}

#region Sources

/// <summary>Where the contents of a <see cref="Results{T}"/> come from.</summary>
internal abstract class Source(Store? store)
{
    public Store? Store { get; } = store;

    public abstract IEnumerable Evaluate();

    /// <summary>Types of objects which can affect the contents.</summary>
    public abstract void CollectTypes(HashSet<Type> types);
}

internal sealed class TableSource(Store store, Type type) : Source(store)
{
    public override IEnumerable Evaluate()
    {
        var table = Store!.TableFor(type);
        var result = Array.CreateInstance(type, table.Count);
        int index = 0;
        foreach (var row in table.Rows)
        {
            if (row != null)
                result.SetValue(row, index++);
        }

        return result;
    }

    public override void CollectTypes(HashSet<Type> types) => types.UnionWith(ModelType.For(type).Reachable);
}

internal sealed class BacklinkSource(Store store, RealmObjectBase target, ModelProperty property) : Source(store)
{
    public override IEnumerable Evaluate()
    {
        int sourceProperty = ModelType.For(property.ValueType).Find(property.BacklinkProperty!).Index;
        var sources = (target.Incoming?.Keys ?? Enumerable.Empty<RealmObjectBase.Link>())
                      .Where(l => l.Property == sourceProperty && l.Source.GetType() == property.ValueType)
                      .Select(l => l.Source)
                      .OrderBy(s => s.Id)
                      .ToArray();

        var result = Array.CreateInstance(property.ValueType, sources.Length);
        Array.Copy(sources, result, sources.Length);
        return result;
    }

    public override void CollectTypes(HashSet<Type> types) => types.UnionWith(ModelType.For(property.ValueType).Reachable);
}

internal sealed class FrozenSource<T>(IReadOnlyList<T> items) : Source(null)
{
    public override IEnumerable Evaluate() => items;

    public override void CollectTypes(HashSet<Type> types)
    {
    }
}

internal sealed class ListSource<T>(Store store, List<T> items, Type owner) : Source(store)
{
    public override IEnumerable Evaluate() => items;
    public override void CollectTypes(HashSet<Type> types) => types.UnionWith(ModelType.For(owner).Reachable);
}

internal sealed class QuerySource(Store? store, Expression expression, Source[] sources) : Source(store)
{
    public override IEnumerable Evaluate() => (IEnumerable)QueryEvaluator.Evaluate(expression)!;

    public override void CollectTypes(HashSet<Type> types)
    {
        foreach (var source in sources)
            source.CollectTypes(types);
    }
}

internal sealed class FilterSource<T>(Results<T> inner, Func<object, bool> predicate) : Source(inner.Source.Store)
{
    public override IEnumerable Evaluate() => inner.Snapshot().Where(item => predicate(item!));
    public override void CollectTypes(HashSet<Type> types) => inner.Source.CollectTypes(types);
}

#endregion

internal interface IResults
{
    Source Source { get; }
    object UntypedSnapshot();
}

/// <summary>The result of a query, which is kept up to date.</summary>
internal sealed class Results<T> : IOrderedQueryable<T>, IRealmCollection<T>, IResults
{
    public Source Source { get; }

    private IReadOnlyList<T>? snapshot;
    private int snapshotVersion;

    public Results(Source source, Expression? expression = null)
    {
        Source = source;
        Expression = expression ?? Expression.Constant(this, typeof(IOrderedQueryable<T>));
    }

    /// <summary>The current contents as a list which won't change.</summary>
    public IReadOnlyList<T> Snapshot()
    {
        if (snapshot == null || (Source.Store != null && snapshotVersion != Source.Store.Version))
        {
            var result = Source.Evaluate();
            snapshot = result as T[] ?? ((IEnumerable<T>)result).ToArray();
            snapshotVersion = Source.Store?.Version ?? 0;
        }

        return snapshot;
    }

    public object UntypedSnapshot() => Snapshot();

    #region IQueryable

    public Type ElementType => typeof(T);
    public Expression Expression { get; }
    public IQueryProvider Provider => ResultsProvider.INSTANCE;

    #endregion

    public IEnumerator<T> GetEnumerator()
    {
        foreach (var item in Snapshot())
        {
            // Items may get removed while iterating. Those which are already gone are skipped, unless it was requested to retain them by freezing.
            if (Source.Store != null && item is RealmObjectBase { IsValid: false })
                continue;

            yield return item;
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public int Count => Snapshot().Count;
    public T this[int index] => Snapshot()[index];

    public int IndexOf(object? item)
    {
        var items = Snapshot();

        for (int i = 0; i < items.Count; i++)
        {
            if (item is RealmObjectBase ? ReferenceEquals(items[i], item) : Equals(items[i], item))
                return i;
        }

        return -1;
    }

    public bool Contains(object? item) => IndexOf(item) >= 0;
    public bool IsValid => true;
    public bool IsFrozen => Source.Store == null;
    public Realm Realm => Source.Store?.SharedRealm.Freeze() ?? frozenRealm ?? throw new InvalidOperationException("Not associated with a database.");
    public ObjectSchema? ObjectSchema => typeof(RealmObjectBase).IsAssignableFrom(typeof(T)) ? new ObjectSchema(ModelType.For(typeof(T))) : null;

    private Realm? frozenRealm;

    public IRealmCollection<T> Freeze() => new Results<T>(new FrozenSource<T>(Snapshot())) { frozenRealm = Source.Store?.SharedRealm.Freeze() ?? frozenRealm };

    public IDisposable SubscribeForNotifications(NotificationCallbackDelegate<T> callback, KeyPathsCollection? keyPathCollection = null)
        => new Subscription<T>(this, callback);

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
}

internal abstract class Subscription(SynchronizationContext? context)
{
    public readonly SynchronizationContext? Context = context;

    public abstract void NotifyCommitted(HashSet<Type> affected, HashSet<RealmObjectBase> modified);

    /// <summary>Invokes the callback if there is anything to tell.</summary>
    public abstract bool Deliver();
}

#pragma warning disable CS8714 // Collections of a database never contain null.
internal sealed class Subscription<T> : Subscription, IDisposable
{
    private readonly Results<T> results;
    private readonly NotificationCallbackDelegate<T> callback;
    private readonly HashSet<Type> types = new();
    private readonly HashSet<RealmObjectBase> modified = new(ReferenceEqualityComparer.Instance);

    private IReadOnlyList<T>? previous;
    private bool pending = true;
    private bool disposed;

    public Subscription(Results<T> results, NotificationCallbackDelegate<T> callback)
        : base(SynchronizationContext.Current)
    {
        this.results = results;
        this.callback = callback;

        results.Source.CollectTypes(types);
        results.Source.Store?.Subscriptions.Add(this);
        schedule();
    }

    // Without a context there is nowhere to deliver to until Realm.Refresh() is called.
    private void schedule() => Context?.Post(_ => Deliver(), null);

    public override void NotifyCommitted(HashSet<Type> affected, HashSet<RealmObjectBase> modified)
    {
        if (!affected.Overlaps(types))
            return;

        // The first notification is always one without changes.
        if (previous != null)
            this.modified.UnionWith(modified);

        if (pending)
            return;

        pending = true;
        schedule();
    }

    public override bool Deliver()
    {
        if (!pending || disposed)
            return false;

        pending = false;
        var current = results.Snapshot();

        if (previous == null)
        {
            previous = current;
            callback(results, null);
            return true;
        }

        var changes = computeChanges(previous, current);
        previous = current;
        modified.Clear();

        if (changes == null)
            return false;

        callback(results, changes);
        return true;
    }

    private ChangeSet? computeChanges(IReadOnlyList<T> before, IReadOnlyList<T> after)
    {
        var comparer = typeof(T).IsValueType || typeof(T) == typeof(string) ? null : (IEqualityComparer<T>)(object)ReferenceEqualityComparer.Instance;
        var oldIndices = new Dictionary<T, int>(before.Count, comparer);
        for (int i = 0; i < before.Count; i++)
            oldIndices[before[i]] = i;

        var inserted = new List<int>();
        var kept = new List<(int from, int to)>();

        for (int i = 0; i < after.Count; i++)
        {
            if (oldIndices.Remove(after[i], out int from))
                kept.Add((from, i));
            else
                inserted.Add(i);
        }

        var deleted = Enumerable.Range(0, before.Count).Except(kept.Select(k => k.from)).ToList();
        var moves = new List<ChangeSet.Move>();

        // Items which aren't part of the longest run in unchanged order have been moved, which is also reported as deletion and insertion.
        if (!isIncreasing(kept))
        {
            var stationary = longestIncreasing(kept);

            foreach (var item in kept.Where(k => !stationary.Contains(k)))
            {
                deleted.Add(item.from);
                inserted.Add(item.to);
                moves.Add(new ChangeSet.Move(item.from, item.to));
            }

            kept.RemoveAll(k => !stationary.Contains(k));
            deleted.Sort();
            inserted.Sort();
        }

        var changed = kept.Where(k => after[k.to] is RealmObjectBase obj && modified.Contains(obj)).ToArray();

        if (inserted.Count == 0 && deleted.Count == 0 && changed.Length == 0)
            return null;

        return new ChangeSet(inserted.ToArray(), changed.Select(c => c.from).Order().ToArray(), changed.Select(c => c.to).ToArray(), deleted.ToArray(), moves.ToArray(),
            after.Count == 0 && before.Count > 0);
    }

    private static bool isIncreasing(List<(int from, int to)> items)
    {
        for (int i = 1; i < items.Count; i++)
        {
            if (items[i].from < items[i - 1].from)
                return false;
        }

        return true;
    }

    private static HashSet<(int, int)> longestIncreasing(List<(int from, int to)> items)
    {
        var tails = new List<int>();
        int[] previous = new int[items.Count];

        for (int i = 0; i < items.Count; i++)
        {
            int low = 0, high = tails.Count;

            while (low < high)
            {
                int middle = (low + high) / 2;
                if (items[tails[middle]].from < items[i].from)
                    low = middle + 1;
                else
                    high = middle;
            }

            previous[i] = low > 0 ? tails[low - 1] : -1;
            if (low == tails.Count)
                tails.Add(i);
            else
                tails[low] = i;
        }

        var result = new HashSet<(int, int)>();
        for (int i = tails.Count > 0 ? tails[^1] : -1; i >= 0; i = previous[i])
            result.Add(items[i]);
        return result;
    }

    public void Dispose()
    {
        disposed = true;
        results.Source.Store?.Subscriptions.Remove(this);
    }
}

public static class CollectionExtensions
{
    public static IRealmCollection<T> AsRealmCollection<T>(this IQueryable<T> query) where T : IRealmObjectBase
        => query as IRealmCollection<T> ?? throw new ArgumentException("Not a query of a database.", nameof(query));

    public static IRealmCollection<T> AsRealmCollection<T>(this IList<T> list)
        => list as IRealmCollection<T> ?? throw new ArgumentException("Not a list managed by a database.", nameof(list));

    public static IDisposable SubscribeForNotifications<T>(this IQueryable<T> query, NotificationCallbackDelegate<T> callback, KeyPathsCollection? keyPathCollection = null)
        where T : IRealmObjectBase => query.AsRealmCollection().SubscribeForNotifications(callback, keyPathCollection);

    public static IDisposable SubscribeForNotifications<T>(this IList<T> list, NotificationCallbackDelegate<T> callback, KeyPathsCollection? keyPathCollection = null)
        => list.AsRealmCollection().SubscribeForNotifications(callback, keyPathCollection);

    public static IQueryable<T> Filter<T>(this IQueryable<T> query, string predicate, params QueryArgument[] arguments)
        => query is Results<T> results
            ? new Results<T>(new FilterSource<T>(results, FilterParser.Parse(predicate, arguments.Select(a => a.Value).ToArray())))
            : throw new ArgumentException("Not a query of a database.", nameof(query));

    /// <summary>Moves an item within a list.</summary>
    public static void Move<T>(this IList<T> list, int from, int to)
    {
        var item = list[from];
        list.RemoveAt(from);
        list.Insert(to, item);
    }
}

/// <summary>A value which can be passed to <see cref="CollectionExtensions.Filter{T}"/>.</summary>
public readonly struct QueryArgument
{
    internal object? Value { get; }

    private QueryArgument(object? value)
    {
        Value = value;
    }

    public static implicit operator QueryArgument(bool value) => new(value);
    public static implicit operator QueryArgument(bool? value) => new(value);
    public static implicit operator QueryArgument(byte value) => new(value);
    public static implicit operator QueryArgument(byte? value) => new(value);
    public static implicit operator QueryArgument(short value) => new(value);
    public static implicit operator QueryArgument(short? value) => new(value);
    public static implicit operator QueryArgument(int value) => new(value);
    public static implicit operator QueryArgument(int? value) => new(value);
    public static implicit operator QueryArgument(long value) => new(value);
    public static implicit operator QueryArgument(long? value) => new(value);
    public static implicit operator QueryArgument(float value) => new(value);
    public static implicit operator QueryArgument(float? value) => new(value);
    public static implicit operator QueryArgument(double value) => new(value);
    public static implicit operator QueryArgument(double? value) => new(value);
    public static implicit operator QueryArgument(decimal value) => new(value);
    public static implicit operator QueryArgument(decimal? value) => new(value);
    public static implicit operator QueryArgument(string? value) => new(value);
    public static implicit operator QueryArgument(byte[]? value) => new(value);
    public static implicit operator QueryArgument(Guid value) => new(value);
    public static implicit operator QueryArgument(Guid? value) => new(value);
    public static implicit operator QueryArgument(DateTimeOffset value) => new(value);
    public static implicit operator QueryArgument(DateTimeOffset? value) => new(value);
    public static implicit operator QueryArgument(RealmObjectBase? value) => new(value);
}

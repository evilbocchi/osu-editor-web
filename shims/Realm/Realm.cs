using Realms.Schema;

namespace Realms;

public class RealmConfiguration(string? optionalPath = null)
{
    public delegate void MigrationCallbackDelegate(Migration migration, ulong oldSchemaVersion);

    public string DatabasePath { get; } = Path.GetFullPath(optionalPath ?? "default.realm");
    public ulong SchemaVersion { get; set; }
    public MigrationCallbackDelegate? MigrationCallback { get; set; }
    public string? FallbackPipePath { get; set; }
    public bool IsReadOnly { get; set; }
    public ulong? MaxNumberOfActiveVersions { get; set; }
}

public class Migration
{
    public Realm NewRealm { get; }
    public OldRealm OldRealm { get; }

    internal Migration(Realm newRealm, OldRealm oldRealm)
    {
        NewRealm = newRealm;
        OldRealm = oldRealm;
    }
}

/// <summary>The contents of a database as they were before a migration.</summary>
public class OldRealm
{
    private readonly Journal.State state;

    internal OldRealm(object state)
    {
        this.state = (Journal.State)state;
    }

    public RealmSchema Schema => new RealmSchema(state.Rows.Values.Select(r => r.Type.Name).ToHashSet());
    public OldRealm DynamicApi => this;
    public IQueryable<IRealmObject> All(string className) => Journal.ReadOld(state, className).ToList().AsQueryable<IRealmObject>();
}

public sealed class Realm : IDisposable
{
    private readonly Store store;

    public RealmConfiguration Config { get; }
    public bool IsClosed { get; private set; }
    public bool IsFrozen { get; init; }
    public bool IsInTransaction => store.InTransaction;
    public RealmSchema Schema => new RealmSchema(store.Tables.Values.Select(t => t.Model.StoredName).ToHashSet());
    public RealmDynamicApi DynamicApi => new RealmDynamicApi(this);

    internal Store Store => store;

    internal Realm(Store store, RealmConfiguration config)
    {
        this.store = store;
        Config = config;
    }

    public static Realm GetInstance(string path) => GetInstance(new RealmConfiguration(path));
    public static Realm GetInstance(RealmConfiguration config) => new Realm(Store.Get(config), config);
    public static Task<Realm> GetInstanceAsync(RealmConfiguration config, CancellationToken cancellationToken = default) => Task.FromResult(GetInstance(config));

    public static bool Compact(RealmConfiguration config)
    {
        Store.Get(config).Compact();
        return true;
    }

    public static void DeleteRealm(RealmConfiguration config)
    {
        Store.Forget(config.DatabasePath);
        File.Delete(config.DatabasePath);
    }

    public Realm Freeze() => new Realm(store, Config) { IsFrozen = true };

    /// <summary>
    /// Delivers pending notifications to subscribers on the current thread. The data itself is always up to date.
    /// </summary>
    public bool Refresh()
    {
        bool any = false;

        foreach (var subscription in store.Subscriptions.ToArray())
        {
            if (subscription.Context == SynchronizationContext.Current)
                any |= subscription.Deliver();
        }

        return any;
    }

    public Task<bool> RefreshAsync() => Task.FromResult(Refresh());

    #region Querying

    public IQueryable<T> All<T>() where T : IRealmObject => new Results<T>(new TableSource(store, typeof(T)));

    public T? Find<T>(long? primaryKey) where T : IRealmObject
    {
        if (primaryKey == null)
            return default;

        var key = ModelType.For(typeof(T)).PrimaryKey!;
        return find<T>(Convert.ChangeType(primaryKey.Value, key.ValueType));
    }

    public T? Find<T>(string? primaryKey) where T : IRealmObject => primaryKey == null ? default : find<T>(primaryKey);
    public T? Find<T>(Guid? primaryKey) where T : IRealmObject => primaryKey == null ? default : find<T>(primaryKey.Value);

    private T? find<T>(object key) => (T?)(object?)store.Find(typeof(T), key);

    #endregion

    #region Writing

    public Transaction BeginWrite() => new Transaction(store);
    public Task<Transaction> BeginWriteAsync(CancellationToken cancellationToken = default) => Task.FromResult(BeginWrite());

    public void Write(Action action)
    {
        using var transaction = BeginWrite();
        action();
        transaction.Commit();
    }

    public T Write<T>(Func<T> function)
    {
        using var transaction = BeginWrite();
        var result = function();
        transaction.Commit();
        return result;
    }

    public Task WriteAsync(Action action, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Write(action);
        return Task.CompletedTask;
    }

    public Task<T> WriteAsync<T>(Func<T> function, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Write(function));
    }

    public T Add<T>(T obj, bool update = false) where T : IRealmObject => (T)(IRealmObject)store.Add((RealmObjectBase)(object)obj, update);

    public void Add<T>(IEnumerable<T> objects, bool update = false) where T : IRealmObject
    {
        foreach (var obj in objects)
            Add(obj, update);
    }

    public void Remove(IRealmObjectBase obj) => store.Remove((RealmObjectBase)obj);

    public void RemoveRange<T>(IQueryable<T> range) where T : IRealmObjectBase
    {
        foreach (var obj in range.ToArray())
        {
            if (obj.IsValid)
                Remove(obj);
        }
    }

    public void RemoveAll<T>() where T : IRealmObject => RemoveRange(All<T>());

    public void RemoveAll()
    {
        foreach (var table in store.Tables.Values)
        {
            foreach (var obj in table.Rows.ToArray())
            {
                if (obj != null)
                    store.Remove(obj);
            }
        }
    }

    #endregion

    public void Dispose() => IsClosed = true;
}

public class RealmDynamicApi(Realm realm)
{
    public IQueryable<IRealmObject> All(string className)
        => realm.Store.Tables.Values.SingleOrDefault(t => t.Model.StoredName == className)?.Rows.OfType<IRealmObject>().ToList().AsQueryable()
           ?? Enumerable.Empty<IRealmObject>().AsQueryable();
}

public enum TransactionState
{
    Running,
    Committed,
    RolledBack,
}

public sealed class Transaction : IDisposable
{
    private readonly Store store;
    private readonly int level;

    public TransactionState State { get; private set; }

    internal Transaction(Store store)
    {
        this.store = store;
        level = store.Begin();
    }

    public void Commit()
    {
        ensureRunning();
        store.Commit(level);
        State = TransactionState.Committed;
    }

    public Task CommitAsync(CancellationToken cancellationToken = default)
    {
        Commit();
        return Task.CompletedTask;
    }

    public void Rollback()
    {
        ensureRunning();
        store.Rollback(level);
        State = TransactionState.RolledBack;
    }

    private void ensureRunning()
    {
        if (State != TransactionState.Running)
            throw new RealmInvalidTransactionException("The transaction has already been completed.");
    }

    public void Dispose()
    {
        if (State == TransactionState.Running)
            Rollback();
    }
}

public class RealmException(string message) : Exception(message);

public class RealmInvalidTransactionException(string message) : RealmException(message);

public class RealmInvalidObjectException(string message) : RealmException(message);

public class RealmObjectManagedByAnotherRealmException(string message) : RealmException(message);

public class RealmDuplicatePrimaryKeyValueException(string message) : RealmException(message);

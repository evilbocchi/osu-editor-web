using System.ComponentModel;
using System.Linq.Expressions;
using NUnit.Framework;
using Realms;
using Realms.Exceptions;
using RealmInstance = Realms.Realm;

namespace Realm.Tests;

[TestFixture]
public class RealmTest
{
    private string path = null!;
    private RealmInstance realm = null!;

    [SetUp]
    public void SetUp()
    {
        // Makes notifications only get delivered by Refresh().
        SynchronizationContext.SetSynchronizationContext(null);

        path = System.IO.Path.Combine(TestContext.CurrentContext.WorkDirectory, $"{Guid.NewGuid()}.realm");
        realm = open();
    }

    [TearDown]
    public void TearDown() => File.Delete(path);

    private RealmInstance open(ulong version = 1, RealmConfiguration.MigrationCallbackDelegate? migration = null)
        => RealmInstance.GetInstance(new RealmConfiguration(path) { SchemaVersion = version, MigrationCallback = migration });

    /// <summary>As if the application was restarted.</summary>
    private void reopen(ulong version = 1, RealmConfiguration.MigrationCallbackDelegate? migration = null)
    {
        Store.Forget(path);
        realm = open(version, migration);
    }

    private Album addAlbum(string title = "first", Action<Album>? configure = null)
    {
        var album = new Album { Title = title };
        configure?.Invoke(album);
        return realm.Write(() => realm.Add(album));
    }

    [Test]
    public void UnmanagedObjectsBehaveNormally()
    {
        var album = new Album { Title = "a" };
        album.Songs.Add(new Song("s"));

        Assert.That(album.IsManaged, Is.False);
        Assert.That(album.SongCount, Is.EqualTo(1));
        Assert.That(album.YearInt, Is.EqualTo(-1));
        Assert.That(new Artist().Albums, Is.Empty);
    }

    [Test]
    public void EverythingSurvivesReopening()
    {
        var artist = new Artist { ID = 5, Name = "someone" };
        var date = new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.FromHours(2));

        var album = addAlbum(configure: a =>
        {
            a.Artist = artist;
            a.Cover = new Cover { Path = "p", Photographer = artist };
            a.Released = date;
            a.Rating = 0.5;
            a.Tags.Add("x");
            a.Tags.Add("y");
            a.Songs.Add(new Song("one") { Album = a, Plays = long.MaxValue });
            a.Songs.Add(new Song("two") { Album = a });
        });
        var id = album.ID;

        for (int i = 0; i < 2; i++)
        {
            reopen();

            var loaded = realm.Find<Album>(id)!;
            Assert.That(loaded, Is.Not.SameAs(album));
            Assert.That(loaded.Title, Is.EqualTo("first"));
            Assert.That(loaded.Released, Is.EqualTo(date));
            Assert.That(loaded.Rating, Is.EqualTo(0.5));
            Assert.That(loaded.Tags, Is.EqualTo(new[] { "x", "y" }));
            Assert.That(loaded.Songs.Select(s => s.Name), Is.EqualTo(new[] { "one", "two" }));
            Assert.That(loaded.Songs[0].Plays, Is.EqualTo(long.MaxValue));
            Assert.That(loaded.Songs[0].Album, Is.SameAs(loaded));
            Assert.That(loaded.Cover!.Photographer, Is.SameAs(loaded.Artist));
            Assert.That(loaded.Artist!.Albums.Single(), Is.SameAs(loaded));

            // The second round is after everything was rewritten.
            RealmInstance.Compact(realm.Config);
        }
    }

    [Test]
    public void IncrementalChangesArePersisted()
    {
        var album = addAlbum(configure: a => a.Cover = new Cover { Path = "before" });
        addAlbum("second");
        realm.Write(() => album.Title = "changed");
        realm.Write(() => album.Cover!.Path = "after");
        realm.Write(() => album.Tags.Add("tag"));
        realm.Write(() => realm.Remove(realm.All<Album>().Single(a => a.Title == "second")));

        reopen();

        var loaded = realm.All<Album>().Single();
        Assert.That(loaded.Title, Is.EqualTo("changed"));
        Assert.That(loaded.Cover!.Path, Is.EqualTo("after"));
        Assert.That(loaded.Tags, Is.EqualTo(new[] { "tag" }));
    }

    [Test]
    public void IncompleteWritesAreIgnored()
    {
        var album = addAlbum();
        long length = new FileInfo(path).Length;
        realm.Write(() => album.Title = "interrupted");

        using (var stream = File.OpenWrite(path))
            stream.SetLength(stream.Length - 3);

        reopen();
        Assert.That(realm.All<Album>().Single().Title, Is.EqualTo("first"));
        Assert.That(new FileInfo(path).Length, Is.EqualTo(length));

        realm.Write(() => realm.All<Album>().Single().Title = "again");
        reopen();
        Assert.That(realm.All<Album>().Single().Title, Is.EqualTo("again"));
    }

    [Test]
    public void ModifyingOutsideOfTransactionThrows()
    {
        var album = addAlbum();
        Assert.Throws<RealmInvalidTransactionException>(() => album.Title = "x");
        Assert.Throws<RealmInvalidTransactionException>(() => album.Tags.Add("x"));
        Assert.Throws<RealmInvalidTransactionException>(() => realm.Add(new Album()));
        Assert.Throws<RealmInvalidTransactionException>(() => realm.Remove(album));
    }

    [Test]
    public void RollbackRestoresEverything()
    {
        var artist = new Artist { ID = 1 };
        var album = addAlbum(configure: a =>
        {
            a.Artist = artist;
            a.Cover = new Cover { Path = "p" };
            a.Songs.Add(new Song("one") { Album = a });
            a.Tags.Add("x");
        });
        var cover = album.Cover;
        var song = album.Songs[0];
        var added = new Song("two");

        using (realm.BeginWrite())
        {
            album.Title = "changed";
            album.Cover = new Cover { Path = "other" };
            album.Tags.Clear();
            album.Songs.Add(added);
            realm.Remove(song);
            realm.Remove(artist);
            Assert.That(album.Artist, Is.Null);
            Assert.That(album.Songs, Is.EqualTo(new[] { added }));
            Assert.That(cover!.IsValid, Is.False);
            realm.Remove(album);
        }

        Assert.That(album.IsValid);
        Assert.That(album.Title, Is.EqualTo("first"));
        Assert.That(album.Cover, Is.SameAs(cover));
        Assert.That(cover!.IsValid);
        Assert.That(album.Tags, Is.EqualTo(new[] { "x" }));
        Assert.That(album.Songs, Is.EqualTo(new[] { song }));
        Assert.That(album.Artist, Is.SameAs(artist));
        Assert.That(artist.Albums.Single(), Is.SameAs(album));
        Assert.That(added.IsManaged, Is.False);
        Assert.That(realm.All<Song>().Count(), Is.EqualTo(1));
        Assert.That(realm.Find<Song>("one"), Is.SameAs(song));

        // Unmanaged again, so can be used again.
        realm.Write(() => album.Songs.Add(added));
        Assert.That(realm.All<Song>().Count(), Is.EqualTo(2));
    }

    [Test]
    public void NestedTransactions()
    {
        var album = addAlbum();

        using (var outer = realm.BeginWrite())
        {
            album.Title = "outer";
            using (realm.BeginWrite())
                album.Title = "inner";
            Assert.That(album.Title, Is.EqualTo("outer"));
            outer.Commit();
        }

        reopen();
        Assert.That(realm.All<Album>().Single().Title, Is.EqualTo("outer"));
    }

    [Test]
    public void RemovalClearsReferences()
    {
        var artist = new Artist { ID = 1 };
        var album = addAlbum(configure: a =>
        {
            a.Artist = artist;
            a.Cover = new Cover { Photographer = artist };
            a.Songs.Add(new Song("one") { Album = a });
        });
        var song = album.Songs[0];

        Assert.That(artist.BacklinksCount, Is.EqualTo(2));
        realm.Write(() => realm.Remove(album));

        Assert.That(album.IsValid, Is.False);
        Assert.That(song.Album, Is.Null);
        Assert.That(song.BacklinksCount, Is.Zero);
        Assert.That(artist.BacklinksCount, Is.Zero);
        Assert.That(realm.Find<Album>(album.ID), Is.Null);
    }

    [Test]
    public void DuplicatePrimaryKeys()
    {
        addAlbum(configure: a => a.Artist = new Artist { ID = 1, Name = "old" });

        Assert.Throws<RealmDuplicatePrimaryKeyValueException>(() => realm.Write(() => realm.Add(new Artist { ID = 1 })));

        var result = realm.Write(() => realm.Add(new Artist { ID = 1, Name = "new" }, true));
        Assert.That(realm.All<Artist>().Single(), Is.SameAs(result));
        Assert.That(realm.All<Album>().Single().Artist!.Name, Is.EqualTo("new"));
    }

    [Test]
    public void ListAssignedByConstructor()
    {
        var album = new Album(new List<string> { "x" });
        realm.Write(() => realm.Add(album));
        realm.Write(() => album.Tags.Add("y"));
        reopen();
        Assert.That(realm.All<Album>().Single().Tags, Is.EqualTo(new[] { "x", "y" }));
    }

    [Test]
    public void Queries()
    {
        var artist = new Artist { ID = 1, Name = "someone" };
        addAlbum("a", a => (a.YearInt, a.Artist) = (3, artist));
        addAlbum("b", a => a.YearInt = 1);
        addAlbum("c", a => (a.YearInt, a.Artist, a.Deleted) = (2, artist, true));

        string titles(Expression<Func<Album, bool>> predicate) => string.Concat(realm.All<Album>().Where(predicate).AsEnumerable().Select(a => a.Title));

        Assert.Multiple(() =>
        {
            Assert.That(titles(a => !a.Deleted), Is.EqualTo("ab"));
            Assert.That(titles(a => a.Artist == null), Is.EqualTo("b"));
            Assert.That(titles(a => a.Artist!.Name == "someone"), Is.EqualTo("ac"));
            Assert.That(titles(a => a.Artist!.Name != "someone"), Is.EqualTo("b"));
            Assert.That(titles(a => a.Artist!.Name == null), Is.EqualTo("b"));
            Assert.That(titles(a => a.Artist!.ID == 0), Is.Empty);
            Assert.That(titles(a => a.Artist!.Name.StartsWith("some")), Is.EqualTo("ac"));
            Assert.That(titles(a => a.Artist!.ID == 0 || a.Title == "b"), Is.EqualTo("b"));
            Assert.That(realm.All<Album>().OrderBy(a => a.YearInt).ThenBy(a => a.Title).Select(a => a.Title), Is.EqualTo(new[] { "b", "c", "a" }));
            Assert.That(realm.All<Album>().OrderByDescending(a => a.YearInt).First().Title, Is.EqualTo("a"));
            Assert.That(realm.All<Album>().Count(a => a.Deleted), Is.EqualTo(1));
            Assert.That(realm.All<Album>().Any(a => a.Title == "z"), Is.False);
            Assert.That(realm.All<Album>().FirstOrDefault(a => a.Title == "z"), Is.Null);
        });
    }

    [TestCase("Deleted == false", "ab")]
    [TestCase("Artist.Name == 'someone else'", "a")]
    [TestCase("Artist.Name == \"someone else\" && Deleted == false", "a")]
    [TestCase("Artist.ID == $0", "a")]
    [TestCase("Artist.ID == $0 OR Title = 'b'", "ab")]
    [TestCase("NOT (Artist.ID == $0) AND YearInt < 2", "b")]
    [TestCase("Artist == null", "bc")]
    [TestCase("YearInt IN { 1,2 }", "bc")]
    [TestCase("Year > 1 && (Rating == null || Rating > 5)", "ac")]
    [TestCase("Songs.@count = 0", "bc")]
    [TestCase("ANY Songs.Plays > 4", "a")]
    [TestCase("Songs.Plays > 5", "")]
    [TestCase("ANY Tags CONTAINS[c] 'ROCK'", "b")]
    [TestCase("Title LIKE '?'", "abc")]
    public void Filters(string filter, string expected)
    {
        addAlbum("a", a =>
        {
            a.YearInt = 3;
            a.Artist = new Artist { ID = 1, Name = "someone else" };
            a.Songs.Add(new Song("1") { Plays = 5 });
        });
        addAlbum("b", a =>
        {
            a.YearInt = 1;
            a.Tags.Add("punk rock");
        });
        addAlbum("c", a => (a.YearInt, a.Deleted) = (2, true));

        Assert.That(string.Concat(realm.All<Album>().Filter(filter, 1).AsEnumerable().Select(a => a.Title)), Is.EqualTo(expected));
    }

    [Test]
    public void InvalidFiltersThrow()
    {
        Assert.Throws<RealmException>(() => realm.All<Album>().Filter("Title == 'a' garbage"));
        Assert.Throws<RealmException>(() => realm.All<Album>().Filter("Title ~ 'a'"));
    }

    [Test]
    public void ModifyingWhileIterating()
    {
        for (int i = 0; i < 10; i++)
            addAlbum(i.ToString());

        realm.Write(() =>
        {
            foreach (var album in realm.All<Album>().Where(a => !a.Deleted))
                album.Deleted = true;
            foreach (var album in realm.All<Album>().Where(a => a.Deleted))
                realm.Remove(album);
        });

        Assert.That(realm.All<Album>(), Is.Empty);
    }

    [Test]
    public void Notifications()
    {
        var received = new List<(string[] titles, ChangeSet? changes)>();
        var a = addAlbum("a", x => x.Songs.Add(new Song("song")));
        var b = addAlbum("b");

        using (realm.All<Album>().Where(x => !x.Deleted).SubscribeForNotifications((sender, changes) => received.Add((sender.Select(s => s.Title).ToArray(), changes))))
        {
            Assert.That(received, Is.Empty);

            realm.Refresh();
            Assert.That(received.Single().titles, Is.EqualTo(new[] { "a", "b" }));
            Assert.That(received.Single().changes, Is.Null);
            received.Clear();

            // Several transactions are coalesced.
            addAlbum("c");
            realm.Write(() => a.Deleted = true);
            realm.Write(() => b.Title = "B");
            realm.Refresh();

            var (titles, first) = received.Single();
            Assert.That(titles, Is.EqualTo(new[] { "B", "c" }));
            Assert.That(first!.DeletedIndices, Is.EqualTo(new[] { 0 }));
            Assert.That(first.InsertedIndices, Is.EqualTo(new[] { 1 }));
            Assert.That(first.ModifiedIndices, Is.EqualTo(new[] { 1 }));
            Assert.That(first.NewModifiedIndices, Is.EqualTo(new[] { 0 }));
            received.Clear();

            // Not part of the results, and unrelated.
            realm.Write(() => a.Title = "x");
            realm.Write(() => realm.Add(new Artist { ID = 9 }));
            realm.Refresh();
            Assert.That(received, Is.Empty);

            // Changes to linked objects count.
            realm.Write(() => a.Deleted = false);
            realm.Refresh();
            received.Clear();
            realm.Write(() => a.Songs[0].Plays++);
            realm.Refresh();
            Assert.That(received.Single().changes!.NewModifiedIndices, Is.EqualTo(new[] { 0 }));
            received.Clear();
        }

        realm.Write(() => realm.RemoveAll<Album>());
        realm.Refresh();
        Assert.That(received, Is.Empty);
    }

    [Test]
    public void MovesAreReported()
    {
        foreach (int year in new[] { 1, 2, 3, 4 })
            addAlbum(year.ToString(), a => a.YearInt = year);

        ChangeSet? last = null;
        realm.All<Album>().OrderBy(a => a.YearInt).SubscribeForNotifications((_, changes) => last = changes);
        realm.Refresh();

        realm.Write(() => realm.All<Album>().Single(a => a.YearInt == 1).YearInt = 5);
        realm.Refresh();

        Assert.That(last!.DeletedIndices, Is.EqualTo(new[] { 0 }));
        Assert.That(last.InsertedIndices, Is.EqualTo(new[] { 3 }));
        Assert.That(last.Moves.Single().To, Is.EqualTo(3));
        Assert.That(last.NewModifiedIndices, Is.Empty);
    }

    [Test]
    public void PropertyChanged()
    {
        var album = addAlbum();
        var changed = new List<string?>();
        PropertyChangedEventHandler handler = (_, args) => changed.Add(args.PropertyName);
        album.PropertyChanged += handler;

        using (var transaction = realm.BeginWrite())
        {
            album.Title = "x";
            album.YearInt = 5;
            Assert.That(changed, Is.Empty);
            transaction.Commit();
        }

        Assert.That(changed, Is.EquivalentTo(new[] { "Title", "YearInt" }));
        album.PropertyChanged -= handler;
        realm.Write(() => album.Title = "y");
        Assert.That(changed, Has.Count.EqualTo(2));
    }

    [Test]
    public void FrozenCollectionsKeepContents()
    {
        addAlbum("a");
        addAlbum("b");

        var frozen = realm.All<Album>().AsRealmCollection().Freeze();
        realm.Write(() => realm.RemoveAll<Album>());

        Assert.That(realm.All<Album>(), Is.Empty);
        Assert.That(frozen.Select(a => a.Title), Is.EqualTo(new[] { "a", "b" }));
        frozen.Realm.Dispose();
        Assert.That(realm.IsClosed, Is.False);
    }

    [Test]
    public void Migrations()
    {
        addAlbum(configure: a => a.YearInt = 1999);

        reopen(3, (migration, old) =>
        {
            Assert.That(old, Is.EqualTo(1));
            Assert.That(migration.OldRealm.Schema.TryFindObjectSchema("Album", out _));
            Assert.That(migration.OldRealm.Schema.TryFindObjectSchema("Nonexistent", out _), Is.False);

            dynamic before = migration.OldRealm.DynamicApi.All("Album").ElementAt(0);
            long year = before.Year;
            migration.NewRealm.All<Album>().Single().YearInt = (int)year + 1;
        });

        Assert.That(realm.All<Album>().Single().YearInt, Is.EqualTo(2000));
        reopen(3, (_, _) => Assert.Fail("Already migrated."));
        Assert.That(realm.All<Album>().Single().YearInt, Is.EqualTo(2000));

        var exception = Assert.Throws<RealmException>(() => reopen(2));
        Assert.That(exception!.Message, Does.StartWith("Provided schema version"));
    }

    [Test]
    public void DeletedFileStartsOver()
    {
        addAlbum();
        File.Delete(path);
        realm = open();
        Assert.That(realm.All<Album>(), Is.Empty);
    }

    [Test]
    public void ManyChangesAreCompacted()
    {
        var album = addAlbum(configure: a => a.Title = new string('x', 10000));

        for (int i = 0; i < 300; i++)
            realm.Write(() => album.YearInt = i);

        Assert.That(new FileInfo(path).Length, Is.GreaterThan(2_000_000));
        reopen();
        Assert.That(new FileInfo(path).Length, Is.LessThan(20_000));
        Assert.That(realm.All<Album>().Single().YearInt, Is.EqualTo(299));
    }
}

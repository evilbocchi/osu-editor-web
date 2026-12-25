using Realms;

namespace Realm.Tests;

[MapTo("Album")]
public class Album : RealmObject
{
    [PrimaryKey]
    public Guid ID { get; set; } = Guid.NewGuid();

    public string Title { get; set; } = string.Empty;

    [MapTo("Year")]
    public int YearInt { get; set; } = -1;

    public DateTimeOffset? Released { get; set; }
    public double? Rating { get; set; }
    public bool Deleted { get; set; }

    public Artist? Artist { get; set; }
    public Cover? Cover { get; set; }
    public IList<Song> Songs { get; } = null!;
    public IList<string> Tags { get; } = null!;

    [Ignored]
    public string? Note { get; set; }

    public int SongCount => Songs.Count;

    public Album(IList<string>? tags)
    {
        Tags = tags ?? new List<string>();
    }

    public Album()
    {
    }
}

public class Song : RealmObject
{
    [PrimaryKey]
    public string Name { get; set; } = string.Empty;

    public Album? Album { get; set; }
    public long Plays { get; set; }

    private Song()
    {
    }

    public Song(string name)
    {
        Name = name;
    }
}

public class Artist : RealmObject
{
    [PrimaryKey]
    public int ID { get; set; }

    public string Name { get; set; } = string.Empty;

    [Backlink(nameof(Album.Artist))]
    public IQueryable<Album> Albums { get; } = null!;
}

public class Cover : EmbeddedObject
{
    public string Path { get; set; } = string.Empty;
    public Artist? Photographer { get; set; }
}

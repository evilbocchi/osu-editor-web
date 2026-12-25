using System.Collections.Generic;

namespace ManagedBass;

internal static class LookupTables
{
	public static readonly TagProperties<global::System.Collections.Generic.IEnumerable<string>> Ape = new TagProperties<global::System.Collections.Generic.IEnumerable<string>>
	{
		Title = new string[1] { "title" },
		Artist = new string[1] { "artist" },
		Album = new string[1] { "album" },
		AlbumArtist = new string[1] { "album artist" },
		Track = new string[1] { "track" },
		Year = new string[1] { "year" },
		Genre = new string[1] { "genre" },
		Copyright = new string[1] { "copyright" },
		Encoder = new string[1] { "encodedby" },
		Publisher = new string[1] { "label" },
		Composer = new string[1] { "composer" },
		Conductor = new string[1] { "conductor" },
		Lyricist = new string[1] { "lyricist" },
		Remixer = new string[1] { "remixer" },
		Producer = new string[1] { "producer" },
		Comment = new string[1] { "comment" },
		Grouping = new string[1] { "grouping" },
		Mood = new string[1] { "mood" },
		Rating = new string[1] { "rating" },
		ISRC = new string[1] { "isrc" },
		BPM = new string[1] { "bpm" }
	};

	public static readonly TagProperties<global::System.Collections.Generic.IEnumerable<string>> Ogg = new TagProperties<global::System.Collections.Generic.IEnumerable<string>>
	{
		Title = new string[1] { "title" },
		Artist = new string[1] { "artist" },
		Album = new string[1] { "album" },
		AlbumArtist = new string[1] { "albumartist" },
		Track = new string[1] { "tracknumber" },
		Year = new string[1] { "date" },
		Genre = new string[1] { "genre" },
		Copyright = new string[1] { "copyright" },
		Encoder = new string[1] { "encodedby" },
		Publisher = new string[1] { "label" },
		Composer = new string[1] { "composer" },
		Conductor = new string[1] { "conductor" },
		Lyricist = new string[1] { "lyricist" },
		Remixer = new string[1] { "remixer" },
		Producer = new string[1] { "producer" },
		Comment = new string[1] { "comment" },
		Grouping = new string[1] { "grouping" },
		Mood = new string[1] { "mood" },
		Rating = new string[1] { "rating" },
		ISRC = new string[1] { "isrc" },
		BPM = new string[1] { "bpm" }
	};

	public static readonly TagProperties<global::System.Collections.Generic.IEnumerable<string>> RiffInfo = new TagProperties<global::System.Collections.Generic.IEnumerable<string>>
	{
		Title = new string[1] { "inam" },
		Artist = new string[1] { "iart" },
		Album = new string[1] { "iprd" },
		AlbumArtist = new string[1] { "isbj" },
		Track = new string[2] { "itrk", "iprt" },
		Year = new string[1] { "icrd" },
		Genre = new string[1] { "ignr" },
		Copyright = new string[1] { "icop" },
		Encoder = new string[1] { "isft" },
		Publisher = new string[1] { "icms" },
		Composer = new string[1] { "ieng" },
		Conductor = new string[1] { "itch" },
		Lyricist = new string[1] { "iwri" },
		Remixer = new string[1] { "iedt" },
		Producer = new string[1] { "ipro" },
		Comment = new string[1] { "icmt" },
		Grouping = new string[1] { "isrf" },
		Mood = new string[1] { "ikey" },
		Rating = new string[1] { "ishp" },
		ISRC = new string[1] { "isrc" },
		BPM = new string[1] { "ibpm" }
	};

	public static readonly TagProperties<global::System.Collections.Generic.IEnumerable<string>> Mp4 = new TagProperties<global::System.Collections.Generic.IEnumerable<string>>
	{
		Title = new string[1] { "©nam" },
		Artist = new string[1] { "©art" },
		Album = new string[1] { "©alb" },
		AlbumArtist = new string[1] { "aart" },
		Track = new string[1] { "trkn" },
		Year = new string[1] { "©day" },
		Genre = new string[1] { "©gen" },
		Copyright = new string[1] { "cprt" },
		Encoder = new string[1] { "©too" },
		Composer = new string[1] { "©wrt" },
		Comment = new string[1] { "©cmt" },
		Grouping = new string[1] { "©grp" },
		Rating = new string[1] { "rtng" }
	};

	public static readonly TagProperties<global::System.Collections.Generic.IEnumerable<string>> Id3v2 = new TagProperties<global::System.Collections.Generic.IEnumerable<string>>
	{
		Title = new string[2] { "TIT2", "TT2" },
		Artist = new string[2] { "TPE1", "TP1" },
		Album = new string[2] { "TALB", "TAL" },
		AlbumArtist = new string[2] { "TPE2", "TP2" },
		Subtitle = new string[2] { "TIT3", "TT3" },
		Track = new string[2] { "TRK", "TRCK" },
		Year = new string[2] { "TYER", "TYE" },
		Genre = new string[2] { "TCON", "TCO" },
		Copyright = new string[2] { "TCOP", "TCR" },
		Encoder = new string[2] { "TENC", "TEN" },
		Publisher = new string[2] { "TPUB", "TPB" },
		Composer = new string[2] { "TCOM", "TCM" },
		Conductor = new string[2] { "TPE3", "TP3" },
		Lyricist = new string[2] { "TEXT", "TXT" },
		Remixer = new string[2] { "TPE4", "TP4" },
		Producer = new string[1] { "TIPL" },
		Comment = new string[2] { "COMM", "COM" },
		Grouping = new string[2] { "TIT1", "TT1" },
		Mood = new string[1] { "TMOO" },
		Rating = new string[1] { "POPM" },
		ISRC = new string[1] { "TSCR" },
		BPM = new string[2] { "TBPM", "TBP" }
	};
}

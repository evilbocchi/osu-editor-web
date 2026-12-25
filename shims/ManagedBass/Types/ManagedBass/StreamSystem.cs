namespace ManagedBass;

/// <summary>
/// User file system flag to be used with <see cref="M:ManagedBass.Bass.CreateStream(ManagedBass.StreamSystem,ManagedBass.BassFlags,ManagedBass.FileProcedures,System.IntPtr)" />
/// </summary>
public enum StreamSystem
{
	/// <summary>
	/// Unbuffered file system (like also used by <see cref="M:ManagedBass.Bass.CreateStream(System.String,System.Int64,System.Int64,ManagedBass.BassFlags)" />).
	/// <para>
	/// The unbuffered file system is what is used by <see cref="M:ManagedBass.Bass.CreateStream(System.String,System.Int64,System.Int64,ManagedBass.BassFlags)" />.
	/// In this system, BASS does not do any intermediate buffering - it simply requests data from the file as and when it needs it.
	/// This means that reading (<see cref="T:ManagedBass.FileReadProcedure" />) must be quick,
	/// otherwise the decoding will be delayed and playback Buffer underruns (old data repeated) are a possibility.
	/// It's not so important for seeking (<see cref="T:ManagedBass.FileSeekProcedure" />) to be fast, as that is generally not required during decoding, except when looping a file.
	/// </para>
	/// </summary>
	NoBuffer,
	/// <summary>
	/// Buffered file system (like also used by <see cref="M:ManagedBass.Bass.CreateStream(System.String,System.Int32,ManagedBass.BassFlags,ManagedBass.DownloadProcedure,System.IntPtr)" />).
	/// <para>
	/// The buffered file system is what is used by <see cref="M:ManagedBass.Bass.CreateStream(System.String,System.Int32,ManagedBass.BassFlags,ManagedBass.DownloadProcedure,System.IntPtr)" />.
	/// As the name suggests, data from the file is buffered so that it's readily available for decoding -
	/// BASS creates a thread dedicated to "downloading" the data. This is ideal for when the data is coming from a source that has high latency, like the internet.
	/// It's not possible to seek in buffered file streams, until the download has reached the requested position - it's not possible to seek at all if it's being streamed in blocks.
	/// </para>
	/// </summary>
	Buffer,
	/// <summary>
	/// Buffered, with the data pushed to BASS via <see cref="M:ManagedBass.Bass.StreamPutFileData(System.Int32,System.IntPtr,System.Int32)" />.
	/// <para>
	/// The push buffered file system is the same as <see cref="F:ManagedBass.StreamSystem.Buffer" />, except that instead of the file data being pulled from the <see cref="T:ManagedBass.FileReadProcedure" /> function in a "download" thread,
	/// the data is pushed to BASS via <see cref="M:ManagedBass.Bass.StreamPutFileData(System.Int32,System.IntPtr,System.Int32)" />.
	/// A <see cref="T:ManagedBass.FileReadProcedure" /> function is still required, to get the initial data used in the creation of the stream.
	/// </para>
	/// </summary>
	BufferPush
}

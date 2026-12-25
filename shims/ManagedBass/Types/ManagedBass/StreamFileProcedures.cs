using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ManagedBass;

/// <summary>
/// <see cref="T:ManagedBass.FileProcedures" /> for use with .Net <see cref="T:System.IO.Stream" />.
/// </summary>
internal class StreamFileProcedures : FileProcedures
{
	private readonly Stream _stream;

	private byte[] b;

	/// <summary>
	/// Creates a new instance of <see cref="T:ManagedBass.StreamFileProcedures" />.
	/// </summary>
	/// <param name="InputStream">The <see cref="T:System.IO.Stream" /> to wrap.</param>
	public StreamFileProcedures(Stream InputStream)
	{
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		_stream = InputStream;
		if (!_stream.CanRead)
		{
			throw new ArgumentException("Provide a readable stream", "InputStream");
		}
		Close = [CompilerGenerated] (global::System.IntPtr M) =>
		{
			_stream.Dispose();
		};
		Length = [CompilerGenerated] (global::System.IntPtr M) => _stream.Length;
		Read = ReadProc;
		Seek = SeekProc;
	}

	private int ReadProc(global::System.IntPtr Buffer, int Length, global::System.IntPtr User)
	{
		try
		{
			if (b == null || b.Length < Length)
			{
				b = new byte[Length];
			}
			int num = _stream.Read(b, 0, Length);
			Marshal.Copy(b, 0, Buffer, num);
			return num;
		}
		catch
		{
			return 0;
		}
	}

	private bool SeekProc(long Offset, global::System.IntPtr User)
	{
		if (!_stream.CanSeek)
		{
			return false;
		}
		try
		{
			_stream.Seek(Offset, (SeekOrigin)1);
			return true;
		}
		catch
		{
			return false;
		}
	}
}

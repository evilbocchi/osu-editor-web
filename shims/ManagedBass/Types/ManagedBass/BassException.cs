using System;

namespace ManagedBass;

/// <summary>
/// An Exception wrapping <see cref="P:ManagedBass.Bass.LastError" /> or BassAsio.LastError.
/// </summary>
public class BassException : global::System.Exception
{
	/// <summary>
	/// Gets the Bass Error Code.
	/// </summary>
	public Errors ErrorCode { get; }

	/// <summary>
	/// Creates a new instance of <see cref="T:ManagedBass.BassException" /> with <see cref="P:ManagedBass.Bass.LastError" />.
	/// </summary>
	public BassException()
		: this(Bass.LastError)
	{
	}

	/// <summary>
	/// Creates a new instance of <see cref="T:ManagedBass.BassException" /> with provided Error code.
	/// </summary>
	public BassException(Errors ErrorCode)
		: base($"Error: {ErrorCode}")
	{
		this.ErrorCode = ErrorCode;
	}
}

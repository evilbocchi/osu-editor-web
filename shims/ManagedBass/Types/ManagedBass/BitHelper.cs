namespace ManagedBass;

/// <summary>
/// Helps perform certain operations on primative types that deal with bits
/// </summary>
public static class BitHelper
{
	/// <summary>
	/// The return value is the high-order double word of the specified value.
	/// </summary>
	public static long HiDword(this long DWord)
	{
		return DWord >>> 32;
	}

	/// <summary>
	/// The return value is the low-order word of the specified value.
	/// </summary>
	public static long LoDword(this long DWord)
	{
		return DWord & 0xFFFFFFFFu;
	}

	/// <summary>
	/// The return value is the high-order word of the specified value.
	/// </summary>
	public static int HiWord(this int DWord)
	{
		return DWord >>> 16;
	}

	/// <summary>
	/// The return value is the low-order word of the specified value.
	/// </summary>
	public static int LoWord(this int DWord)
	{
		return DWord & 0xFFFF;
	}

	/// <summary>
	/// The return value is the high-order byte of the specified value.
	/// </summary>
	public static byte HiByte(this short Word)
	{
		return (byte)(Word >> 8);
	}

	/// <summary>
	/// The return value is the low-order byte of the specified value.
	/// </summary>
	public static byte LoByte(this short Word)
	{
		return (byte)(Word & 0xFF);
	}

	/// <summary>
	/// Make an short from 2-bytes.
	/// </summary>
	public static short MakeWord(byte Low, byte High)
	{
		return (short)(Low | (ushort)(High << 8));
	}

	/// <summary>
	/// Make an integer putting <paramref name="Low" /> in low 2-bytes and <paramref name="High" /> in high 2-bytes.
	/// </summary>
	public static int MakeLong(short Low, short High)
	{
		return (ushort)Low | (High << 16);
	}
}

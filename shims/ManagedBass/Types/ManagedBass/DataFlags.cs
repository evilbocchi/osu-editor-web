using System;

namespace ManagedBass;

/// <summary>
/// Flags to be used with <see cref="M:ManagedBass.Bass.ChannelGetData(System.Int32,System.IntPtr,System.Int32)" />.
/// </summary>
[Flags]
public enum DataFlags
{
	/// <summary>
	/// Query how much data is buffered
	/// </summary>
	Available = 0,
	/// <summary>
	/// FFT flag: FFT for each channel, else all combined
	/// </summary>
	FFTIndividual = 0x10,
	/// <summary>
	/// FFT flag: no Hanning window
	/// </summary>
	FFTNoWindow = 0x20,
	/// <summary>
	/// FFT flag: pre-remove DC bias
	/// </summary>
	FFTRemoveDC = 0x40,
	/// <summary>
	/// FFT flag: return complex data
	/// </summary>
	FFTComplex = 0x80,
	/// <summary>
	/// flag: return 8.24 fixed-point data (Android)
	/// </summary>
	Fixed = 0x20000000,
	/// <summary>
	/// flag: return floating-point sample data
	/// </summary>
	Float = 0x40000000,
	/// <summary>
	/// 256 sample FFT (returns 128 floating-point values)
	/// </summary>
	FFT256 = -2147483648,
	/// <summary>
	/// 512 sample FFT (returns 256 floating-point values)
	/// </summary>
	FFT512 = -2147483647,
	/// <summary>
	/// 1024 sample FFT (returns 512 floating-point values)
	/// </summary>
	FFT1024 = -2147483646,
	/// <summary>
	/// 2048 sample FFT (returns 1024 floating-point values)
	/// </summary>
	FFT2048 = -2147483645,
	/// <summary>
	/// 4096 sample FFT (returns 2048 floating-point values)
	/// </summary>
	FFT4096 = -2147483644,
	/// <summary>
	/// 8192 sample FFT (returns 4096 floating-point values)
	/// </summary>
	FFT8192 = -2147483643,
	/// <summary>
	/// 16384 sample FFT (returns 8192 floating-point values)
	/// </summary>
	FFT16384 = -2147483642,
	/// <summary>
	/// 32768 FFT
	/// </summary>
	FFT32768 = -2147483641
}

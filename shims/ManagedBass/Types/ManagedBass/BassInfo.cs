using System;

namespace ManagedBass;

/// <summary>
/// Used with <see cref="M:ManagedBass.Bass.GetInfo(ManagedBass.BassInfo@)" /> to retrieve information on the current device.
/// </summary>
/// <remarks>
/// The DSCAPS_SECONDARY flags only indicate which sample formats are supported by hardware mixing.
/// <para><b>Platform-specific</b></para>
/// <para>
/// On Windows, it is possible for speakers to mistakenly be 2 with some devices/drivers when the device in fact supports more speakers.
/// In that case, the <see cref="F:ManagedBass.DeviceInitFlags.CPSpeakers" /> flag can be used (with <see cref="M:ManagedBass.Bass.Init(System.Int32,System.Int32,ManagedBass.DeviceInitFlags,System.IntPtr,System.IntPtr)" />) to use the Windows control panel setting,
/// or the <see cref="F:ManagedBass.DeviceInitFlags.ForcedSpeakerAssignment" /> flag can be used to force the enabling of speaker assignment to up to 8 speakers,
/// even though the device may not really support that many speakers.
/// The result of assigning channels to nonexistent speakers is undefined;
/// they may be heard on other speakers or not heard at all.
/// </para>
/// <para>
/// The flags, hwsize, hwfree, freesam, free3d, minrate, maxrate, eax, and dsver members are only used on Windows, as DirectSound and hardware mixing are only available there.
/// The freq member is not available on Windows prior to Vista.
/// </para>
/// <para>On Windows, the availability of the latency and minbuf values depends on the <see cref="F:ManagedBass.DeviceInitFlags.Latency" /> flag being used when <see cref="M:ManagedBass.Bass.Init(System.Int32,System.Int32,ManagedBass.DeviceInitFlags,System.IntPtr,System.IntPtr)" /> was called.</para>
/// </remarks>
public struct BassInfo
{
	private BASSInfoFlags flags;

	private int hwsize;

	private int hwfree;

	private int freesam;

	private int free3d;

	private int minrate;

	private int maxrate;

	private bool eax;

	private int minbuf;

	private int dsver;

	private int latency;

	private DeviceInitFlags initFlags;

	private int speakers;

	private int freq;

	/// <summary>
	/// The device's total amount of hardware memory.
	/// </summary>
	public int TotalHardwareMemory => hwsize;

	/// <summary>
	/// The device's amount of free hardware memory.
	/// </summary>
	public int FreeHardwareMemory => hwsize;

	/// <summary>
	/// The number of free sample slots in the hardware.
	/// </summary>
	public int FreeSampleSlots => freesam;

	/// <summary>
	/// The number of free 3D sample slots in the hardware.
	/// </summary>
	public int Free3DSampleSlots => free3d;

	/// <summary>
	/// The minimum sample rate supported by the hardware.
	/// </summary>
	public int MinSampleRate => minrate;

	/// <summary>
	/// The maximum sample rate supported by the hardware.
	/// </summary>
	public int MaxSampleRate => maxrate;

	/// <summary>The device supports EAX and has it enabled?
	/// <para>The device's "Hardware acceleration" needs to be set to "Full" in it's "Advanced Properties" setup, else EAX is disabled.</para>
	/// <para>This is always <see langword="false" /> if <see cref="F:ManagedBass.DeviceInitFlags.Device3D" /> was not used when <see cref="M:ManagedBass.Bass.Init(System.Int32,System.Int32,ManagedBass.DeviceInitFlags,System.IntPtr,System.IntPtr)" /> was called.</para>
	/// </summary>
	public bool EAXEnabled => eax;

	/// <summary>The minimum Buffer Length (rounded up to the nearest millisecond) recommended for use with the <see cref="P:ManagedBass.Bass.PlaybackBufferLength" /> config option.
	/// <para>Requires that <see cref="F:ManagedBass.DeviceInitFlags.Latency" /> was used when <see cref="M:ManagedBass.Bass.Init(System.Int32,System.Int32,ManagedBass.DeviceInitFlags,System.IntPtr,System.IntPtr)" /> was called.</para>
	/// </summary>
	public int MinBufferLength => minbuf;

	/// <summary>
	/// DirectSound version.
	/// <para>
	/// 9 = DX9/8/7/5 features are available,
	/// 8 = DX8/7/5 features are available,
	/// 7 = DX7/5 features are available,
	/// 5 = DX5 features are available.
	/// 0 = none of the DX9/8/7/5 features are available.
	/// </para>
	/// </summary>
	public int DSVersion => dsver;

	/// <summary>The delay (rounded up to the nearest millisecond) for playback of HSTREAM/HMUSIC channels to start and be heard.
	/// <para>Requires that <see cref="F:ManagedBass.DeviceInitFlags.Latency" /> was used when <see cref="M:ManagedBass.Bass.Init(System.Int32,System.Int32,ManagedBass.DeviceInitFlags,System.IntPtr,System.IntPtr)" /> was called.</para>
	/// </summary>
	public int Latency => latency;

	/// <summary>
	/// The flags parameter of the <see cref="M:ManagedBass.Bass.Init(System.Int32,System.Int32,ManagedBass.DeviceInitFlags,System.IntPtr,System.IntPtr)" /> call (<see cref="T:ManagedBass.DeviceInitFlags" />).
	/// </summary>
	public DeviceInitFlags InitFlags => initFlags;

	/// <summary>The number of speakers the device/drivers supports... 2 means that there is no support for speaker assignment - this will always be the case with non-WDM drivers in Windows.
	/// <para>It's also possible that it could mistakenly be 2 with some devices/drivers, when the device in fact supports more speakers.</para>
	/// <para>In that case the <see cref="F:ManagedBass.DeviceInitFlags.ForcedSpeakerAssignment" /> or <see cref="F:ManagedBass.DeviceInitFlags.CPSpeakers" /> flag can be used in the <see cref="M:ManagedBass.Bass.Init(System.Int32,System.Int32,ManagedBass.DeviceInitFlags,System.IntPtr,System.IntPtr)" /> call to force the enabling of speaker assignment.</para>
	/// </summary>
	public int SpeakerCount => speakers;

	/// <summary>
	/// The device's current output sample rate. This is only available on Windows Vista and OSX.
	/// </summary>
	public int SampleRate => freq;

	/// <summary>
	/// The device driver has been certified by Microsoft. Always true for WDM drivers.
	/// </summary>
	public bool IsCertified => ((global::System.Enum)flags).HasFlag((global::System.Enum)BASSInfoFlags.Certified);

	/// <summary>
	/// 16-bit samples are supported by hardware mixing.
	/// </summary>
	public bool Supports16BitSamples => ((global::System.Enum)flags).HasFlag((global::System.Enum)BASSInfoFlags.Secondary16Bit);

	/// <summary>
	/// 8-bit samples are supported by hardware mixing.
	/// </summary>
	public bool Supports8BitSamples => ((global::System.Enum)flags).HasFlag((global::System.Enum)BASSInfoFlags.Secondary8Bit);

	/// <summary>
	/// The device supports all sample rates between minrate and maxrate.
	/// </summary>
	public bool SupportsContinuousRate => ((global::System.Enum)flags).HasFlag((global::System.Enum)BASSInfoFlags.ContinuousRate);

	/// <summary>
	/// The device's drivers has DirectSound support
	/// </summary>
	public bool SupportsDirectSound => !((global::System.Enum)flags).HasFlag((global::System.Enum)BASSInfoFlags.EmulatedDrivers);

	/// <summary>
	/// Mono samples are supported by hardware mixing.
	/// </summary>
	public bool SupportsMonoSamples => ((global::System.Enum)flags).HasFlag((global::System.Enum)BASSInfoFlags.Mono);

	/// <summary>
	/// Stereo samples are supported by hardware mixing.
	/// </summary>
	public bool SupportsStereoSamples => ((global::System.Enum)flags).HasFlag((global::System.Enum)BASSInfoFlags.Stereo);
}

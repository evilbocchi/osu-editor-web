using System;

namespace ManagedBass.Wasapi;

/// <summary>
/// BassWasapi initialization flags to be used with <see cref="M:ManagedBass.Wasapi.BassWasapi.Init(System.Int32,System.Int32,System.Int32,ManagedBass.Wasapi.WasapiInitFlags,System.Single,System.Single,ManagedBass.Wasapi.WasapiProcedure,System.IntPtr)" />.
/// </summary>
[Flags]
public enum WasapiInitFlags
{
	/// <summary>
	/// Init the device (endpoint) in shared mode.
	/// </summary>
	Shared = 0,
	/// <summary>
	/// Init the device (endpoint) in exclusive mode.
	/// </summary>
	Exclusive = 1,
	/// <summary>
	/// Automatically choose another sample format if the specified format is not supported.
	/// If possible, a higher sample rate than freq will be used, rather than a lower one.
	/// </summary>
	AutoFormat = 2,
	/// <summary>
	/// Enable double buffering, for use by <see cref="M:ManagedBass.Wasapi.BassWasapi.GetData(System.IntPtr,System.Int32)" /> and <see cref="M:ManagedBass.Wasapi.BassWasapi.GetLevel" />. 
	/// This requires the BASS <see cref="F:ManagedBass.Bass.NoSoundDevice" /> device to have been initilized, via <see cref="M:ManagedBass.Bass.Init(System.Int32,System.Int32,ManagedBass.DeviceInitFlags,System.IntPtr,System.IntPtr)" />.
	/// Internally, a BASS stream is used for that, so the usual <see cref="T:ManagedBass.DataFlags" /> flags are supported.
	/// </summary>
	Buffer = 4,
	/// <summary>
	/// Enables the event-driven WASAPI system.
	/// It is only supported when a <see cref="T:ManagedBass.Wasapi.WasapiProcedure" /> function is provided, ie. not when using <see cref="M:ManagedBass.Wasapi.BassWasapi.PutData(System.IntPtr,System.Int32)" />.
	/// When used with shared mode, the User-provided 'Buffer' and 'period' lengths are ignored 
	/// and WASAPI decides what Buffer to use (<see cref="P:ManagedBass.Wasapi.BassWasapi.Info" /> can be used to check that).
	/// </summary>
	EventDriven = 0x10,
	/// <summary>
	/// buffer and period are in samples rather than seconds.
	/// </summary>
	Samples = 0x20,
	/// <summary>
	/// Apply dither (TPDF) when converting floating-point sample data to the device's format.
	/// This flag only has effect on exclusive mode output.
	/// </summary>
	Dither = 0x40,
	/// <summary>
	/// Request raw mode, which bypasses any sound enhancements that have been enabled on the device. This is only available on Windows 8.1 and above. 
	/// </summary>
	Raw = 0x80,
	/// <summary>
	/// Call the callback function asynchronously. This only applies to event-driven exclusive mode output and is otherwise ignored. When enabled,
	/// a buffer is filled asynchronously in advance. This reduces the chances of underruns but also increases latency by up to one buffer length. If an underrun does occur, a silent buffer (rather than nothing) is still sent to the device, which can prevent sound glitches on some devices following an underrun. 
	/// </summary>
	Async = 0x100,
	/// <summary>
	/// A mask to isolate the category flags. 
	/// </summary>
	CategoryMask = 0xF000,
	/// <summary>
	/// Other audio stream. 
	/// </summary>
	CategoryOther = 0,
	/// <summary>
	/// Unknown flag.
	/// </summary>
	CategoryForegroundMediaOnly = 0x1000,
	/// <summary>
	/// Unknown flag.
	/// </summary>
	CategoryBackgroundMediaCapable = 0x2000,
	/// <summary>
	/// Real-time communications, such as VOIP or chat. 
	/// </summary>
	CategoryCommunications = 0x3000,
	/// <summary>
	/// Alert sounds. For output devices only. 
	/// </summary>
	CategoryAlerts = 0x4000,
	/// <summary>
	/// Sound effects. For output devices only. 
	/// </summary>
	CategorySoundEffects = 0x5000,
	/// <summary>
	/// Game sound effects. For output devices only. 
	/// </summary>
	CategoryGameEffects = 0x6000,
	/// <summary>
	/// Background audio for games. For output devices only. 
	/// </summary>
	CategoryGameMedia = 0x7000,
	/// <summary>
	/// Game chat audio. Similar to COMMUNICATIONS except that this will not attenuate other streams. For output devices only. 
	/// </summary>
	CategoryGameChat = 0x8000,
	/// <summary>
	/// Speech. 
	/// </summary>
	CategorySpeech = 0x9000,
	/// <summary>
	/// Stream that includes audio with dialog. For output devices only. 
	/// </summary>
	CategoryMovie = 0xA000,
	/// <summary>
	/// Stream that includes audio without dialog. For output devices only. 
	/// </summary>
	CategoryMedia = 0xB000
}

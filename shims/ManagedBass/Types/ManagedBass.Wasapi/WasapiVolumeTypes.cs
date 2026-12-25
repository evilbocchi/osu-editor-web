using System;

namespace ManagedBass.Wasapi;

/// <summary>
/// The BassWasapi Volume curve to use with <see cref="M:ManagedBass.Wasapi.BassWasapi.GetVolume(ManagedBass.Wasapi.WasapiVolumeTypes)" /> and <see cref="M:ManagedBass.Wasapi.BassWasapi.SetVolume(ManagedBass.Wasapi.WasapiVolumeTypes,System.Single)" />.
/// </summary>
[Flags]
public enum WasapiVolumeTypes
{
	/// <summary>
	/// Use the device volume.
	/// </summary>
	Device = 0,
	/// <summary>
	/// Logarithmic curve.
	/// </summary>
	LogaritmicCurve = 0,
	/// <summary>
	/// Linear curve.
	/// </summary>
	LinearCurve = 1,
	/// <summary>
	/// Windows' hybrid curve.
	/// </summary>
	WindowsHybridCurve = 2,
	/// <summary>
	/// Use the session volume.
	/// </summary>
	Session = 8
}

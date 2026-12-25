using System;

namespace ManagedBass;

/// <summary>
/// Device Info Flags
/// </summary>
[Flags]
public enum DeviceInfoFlags
{
	/// <summary>
	/// The device is not enabled and not initialized.
	/// </summary>
	None = 0,
	/// <summary>
	/// The device is enabled.
	/// It will not be possible to initialize the device if this flag is not present.
	/// </summary>
	Enabled = 1,
	/// <summary>
	/// The device is the system default.
	/// </summary>
	Default = 2,
	/// <summary>
	/// The device is initialized, ie. <see cref="M:ManagedBass.Bass.Init(System.Int32,System.Int32,ManagedBass.DeviceInitFlags,System.IntPtr,System.IntPtr)" /> or <see cref="M:ManagedBass.Bass.RecordInit(System.Int32)" /> has been called.
	/// </summary>
	Initialized = 4,
	/// <summary>
	/// The device is a Loopback device.
	/// </summary>
	Loopback = 8,
	/// <summary>
	/// Bitmask to identify the device Type.
	/// </summary>
	TypeMask = -16777216
}

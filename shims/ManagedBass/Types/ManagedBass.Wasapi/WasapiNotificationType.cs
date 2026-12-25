namespace ManagedBass.Wasapi;

/// <summary>
/// BassWasapi Notification type to be used with <see cref="M:ManagedBass.Wasapi.BassWasapi.SetNotify(ManagedBass.Wasapi.WasapiNotifyProcedure,System.IntPtr)" />.
/// </summary>
public enum WasapiNotificationType
{
	/// <summary>
	/// The device has been enabled.
	/// </summary>
	Enabled = 0,
	/// <summary>
	/// The device has been disabled.
	/// </summary>
	Disabled = 1,
	/// <summary>
	/// The device is now the default Input device.
	/// </summary>
	DefaultOutput = 2,
	/// <summary>
	/// The device is now the default output device.
	/// </summary>
	DefaultInput = 3,
	/// <summary>
	/// The device has failed and been stopped.
	/// If the device is still enabled and shared mode was being used, then it may be that the device's sample format has changed.
	/// It can be freed and reinitialized, with <see cref="M:ManagedBass.Wasapi.BassWasapi.Free" /> and <see cref="M:ManagedBass.Wasapi.BassWasapi.Init(System.Int32,System.Int32,System.Int32,ManagedBass.Wasapi.WasapiInitFlags,System.Single,System.Single,ManagedBass.Wasapi.WasapiProcedure,System.IntPtr)" />, to resume in that case.
	/// </summary>
	Fail = 256
}

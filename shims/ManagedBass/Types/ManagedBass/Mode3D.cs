namespace ManagedBass;

/// <summary>
/// 3D Channel Mode flags used with <see cref="T:ManagedBass.SampleInfo" />.
/// </summary>
public enum Mode3D
{
	/// <summary>
	/// To be used with <see cref="M:ManagedBass.Bass.ChannelSet3DAttributes(System.Int32,ManagedBass.Mode3D,System.Single,System.Single,System.Int32,System.Int32,System.Single)" />
	/// in order to leave the current 3D processing mode unchanged.
	/// </summary>
	LeaveCurrent = -1,
	/// <summary>
	/// Normal 3D processing
	/// </summary>
	Normal,
	/// <summary>
	/// The channel's 3D position (position/velocity/orientation) are relative to the listener.
	/// When the listener's position/velocity/orientation is changed with <see cref="M:ManagedBass.Bass.Set3DPosition(ManagedBass.Vector3D,ManagedBass.Vector3D,ManagedBass.Vector3D,ManagedBass.Vector3D)" />,
	/// the channel's position relative to the listener does not change.
	/// </summary>
	Relative,
	/// <summary>
	/// Turn off 3D processing on the channel, the sound will be played in the center.
	/// </summary>
	Off
}

using System;

namespace ManagedBass;

/// <summary>
/// Level retrieval flags (to be used with <see cref="M:ManagedBass.Bass.ChannelGetLevel(System.Int32,System.Single[],System.Single,ManagedBass.LevelRetrievalFlags)" />).
/// </summary>
[Flags]
public enum LevelRetrievalFlags
{
	/// <summary>
	/// Retrieves mono levels
	/// </summary>
	All = 0,
	/// <summary>
	/// Retrieves mono levels
	/// </summary>
	Mono = 1,
	/// <summary>
	/// Retrieves stereo levels
	/// </summary>
	Stereo = 2,
	/// <summary>
	/// Optional Flag: If set it returns RMS levels instead of peak leavels
	/// </summary>
	RMS = 4,
	/// <summary>
	/// Apply the current <see cref="F:ManagedBass.ChannelAttribute.Volume" /> and <see cref="F:ManagedBass.ChannelAttribute.Pan" /> values to the level reading. 
	/// </summary>
	VolPan = 8
}

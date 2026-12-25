using System;
using System.Runtime.InteropServices;

namespace ManagedBass;

/// <summary>
/// Used with <see cref="M:ManagedBass.Bass.ChannelGetInfo(System.Int32,ManagedBass.ChannelInfo@)" /> to retrieve information on a channel.
/// </summary>
/// <remarks>
/// A "channel" can be a playing sample (HCHANNEL), a sample stream (HSTREAM), a MOD music (HMUSIC), or a recording (HRECORD).
/// <para>Each "Channel" function can be used with one or more of these channel types.</para>
/// <para>
/// The BassFlags.SoftwareMixing flag indicates whether or not the channel's sample data is being mixed into the final output by the hardware.
/// It does not indicate (in the case of a stream or MOD music) whether the processing required to generate the sample data is being done by the hardware, this processing is always done in software.
/// </para>
/// <para>
/// BASS supports 8/16/32-bit sample data, so if a WAV file, for example, uses another sample resolution, it'll have to be converted by BASS.
/// The <see cref="P:ManagedBass.ChannelInfo.OriginalResolution" /> member can be used to check what the resolution originally was.
/// </para>
/// </remarks>
public struct ChannelInfo
{
	private int freq;

	private int chans;

	private BassFlags flags;

	private ChannelType ctype;

	private int origres;

	private int plugin;

	private int sample;

	private global::System.IntPtr filename;

	internal ChannelInfo(int frequency, int channels, BassFlags flags, ChannelType type, int resolution)
	{
		freq = frequency;
		chans = channels;
		this.flags = flags;
		ctype = type;
		origres = resolution;
		plugin = 0;
		sample = 0;
		filename = global::System.IntPtr.Zero;
	}

	/// <summary>
	/// Default playback rate.
	/// </summary>
	public int Frequency => freq;

	/// <summary>
	/// Number of channels... 1=mono, 2=stereo, etc.
	/// </summary>
	public int Channels => chans;

	/// <summary>
	/// Sample/Stream/Music/Speaker flags.
	/// A combination of <see cref="T:ManagedBass.BassFlags" />.
	/// </summary>
	/// <remarks><b>Platform-specific</b>
	/// <para>
	/// On Linux/iOS/OSX, the <see cref="F:ManagedBass.BassFlags.Unicode" /> flag may not be present even if it was used in the stream's creation, as BASS will have translated the filename to the native UTF-8 form.
	/// On Windows CE, the opposite is true: the <see cref="F:ManagedBass.BassFlags.Unicode" /> flag may be present even if it was not used in the stream's creation, as BASS will have translated the filename to the native UTF-16 form.
	/// </para>
	/// </remarks>
	public BassFlags Flags => flags;

	/// <summary>
	/// The Type of Channel
	/// </summary>
	public ChannelType ChannelType => ctype;

	/// <summary>
	/// The plugin that is handling the channel... 0 = not using a plugin.
	/// <para>
	/// Note this is only available with streams created using the plugin system via the standard BASS stream creation functions, not those created by add-on functions.
	/// Information on the plugin can be retrieved via <see cref="M:ManagedBass.Bass.PluginGetInfo(System.Int32)" />.
	/// </para>
	/// </summary>
	public int Plugin => plugin;

	/// <summary>
	/// The sample that is playing on the channel. (HCHANNEL only)
	/// </summary>
	public int Sample => sample;

	/// <summary>
	/// The resolution which Bass uses for the stream.
	/// </summary>
	public Resolution Resolution
	{
		get
		{
			if (((global::System.Enum)flags).HasFlag((global::System.Enum)BassFlags.Byte))
			{
				return Resolution.Byte;
			}
			if (!((global::System.Enum)flags).HasFlag((global::System.Enum)BassFlags.Float))
			{
				return Resolution.Short;
			}
			return Resolution.Float;
		}
	}

	/// <summary>
	/// The original resolution (bits per sample)... 0 = undefined.
	/// </summary>
	public int OriginalResolution => origres;

	/// <summary>
	/// The filename associated with the channel. (HSTREAM only)
	/// </summary>
	public string FileName
	{
		get
		{
			if (!(filename == global::System.IntPtr.Zero))
			{
				return Marshal.PtrToStringAnsi(filename);
			}
			return null;
		}
	}

	/// <summary>
	/// Is the channel a decoding channel?
	/// </summary>
	public bool IsDecodingChannel => ((global::System.Enum)flags).HasFlag((global::System.Enum)BassFlags.Decode);
}

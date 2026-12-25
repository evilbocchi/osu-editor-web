using System;

namespace ManagedBass.Mix;

/// <summary>
/// Mixer envelope attribute types, used with <see cref="M:ManagedBass.Mix.BassMix.ChannelSetEnvelope(System.Int32,ManagedBass.Mix.MixEnvelope,ManagedBass.Mix.MixerNode[],System.Int32)" />, <see cref="M:ManagedBass.Mix.BassMix.ChannelGetEnvelopePosition(System.Int32,ManagedBass.Mix.MixEnvelope,System.Single@)" /> and <see cref="M:ManagedBass.Mix.BassMix.ChannelSetEnvelopePosition(System.Int32,ManagedBass.Mix.MixEnvelope,System.Int64)" /> to set/retrieve an envelope on a mixer source channel.
/// </summary>
[Flags]
public enum MixEnvelope
{
	/// <summary>
	/// Sample rate.
	/// <para>Envelopes are applied on top of the channel's attributes.
	/// The final sample rate is the product of the channel attribute and the envelope.</para>
	/// </summary>
	Frequency = 1,
	/// <summary>
	/// Volume.
	/// <para>Envelopes are applied on top of the channel's attributes. 
	/// The final volume is the product of the channel attribute and the envelope.</para>
	/// </summary>
	Volume = 2,
	/// <summary>
	/// Panning/Balance.
	/// <para>Envelopes are applied on top of the channel's attributes. 
	/// The final panning is a sum of the channel attribute and envelope.</para>
	/// </summary>
	Pan = Frequency | Volume,
	/// <summary>
	/// Loop the envelope (flag).
	/// </summary>
	Loop = 0x10000,
	/// <summary>
	/// Remove the source from the mixer at the end of the envelope. This is a flag and can be used in combination with any of the above.
	/// </summary>
	Remove = 0x20000
}

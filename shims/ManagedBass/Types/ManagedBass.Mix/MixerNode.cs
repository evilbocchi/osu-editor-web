namespace ManagedBass.Mix;

/// <summary>
/// Used with <see cref="M:ManagedBass.Mix.BassMix.ChannelSetEnvelope(System.Int32,ManagedBass.Mix.MixEnvelope,ManagedBass.Mix.MixerNode[],System.Int32)" /> to set an envelope on a mixer source channel.
/// </summary>
/// <remarks>
/// <para>Envelopes are applied on top of the channel's attributes, as set via <see cref="M:ManagedBass.Bass.ChannelSetAttribute(System.Int32,ManagedBass.ChannelAttribute,System.Single)" />. 
/// In the case of <see cref="F:ManagedBass.Mix.MixEnvelope.Frequency" /> and <see cref="F:ManagedBass.Mix.MixEnvelope.Volume" />, 
/// the final sample rate and volume is a product of the channel attribute and the envelope. 
/// While in the <see cref="F:ManagedBass.Mix.MixEnvelope.Pan" /> case, the final panning is a sum of the channel attribute and envelope.</para>
/// </remarks>
public struct MixerNode
{
	/// <summary>
	/// The postion of the node in bytes. This is based on the mixer's sample format, not the source channel's format!
	/// </summary>
	/// <remarks>Note: Envelopes deal with mixer positions, not sources!</remarks>
	public long Position;

	/// <summary>
	/// The envelope value at the position.
	/// </summary>
	public float Value;
}

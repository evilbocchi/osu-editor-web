using System.Runtime.InteropServices;

namespace ManagedBass.Fx;

/// <summary>
/// Parameters for Reverb Effect.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public class ReverbParameters : IEffectParameter
{
	/// <summary>
	/// Dry (unaffected) signal mix (0.0...1.0, def. 0).
	/// </summary>
	public float fDryMix;

	/// <summary>
	/// Wet (affected) signal mix (0.0...3.0, def. 1.0).
	/// </summary>
	public float fWetMix = 1f;

	/// <summary>
	/// Room size (0.0...1.0, def. 0.5).
	/// </summary>
	public float fRoomSize = 0.5f;

	/// <summary>
	/// Damping factor (0.0...1.0, def. 0.5).
	/// </summary>
	public float fDamp = 0.5f;

	/// <summary>
	/// Stereo width (0.0...1.0, def. 1.0).
	/// </summary>
	/// <remarks>It should at least be 4 for moderate scaling ratios. A value of 32 is recommended for best quality (better quality = higher CPU usage).</remarks>
	public float fWidth = 1f;

	/// <summary>
	/// Mode: 0 = no freeze or 1 = freeze, def. 0 (no freeze).
	/// </summary>
	public int lMode;

	/// <summary>
	/// A <see cref="T:ManagedBass.FXChannelFlags" /> flag to define on which channels to apply the effect. Default: <see cref="F:ManagedBass.FXChannelFlags.All" />
	/// </summary>
	public FXChannelFlags lChannel = (FXChannelFlags)(-1);

	/// <summary>
	/// Gets the <see cref="T:ManagedBass.EffectType" />.
	/// </summary>
	public EffectType FXType => (EffectType)65558;

	public ReverbParameters()
	{
		//IL_002e: Unknown result type (might be due to invalid IL or missing references)
	}
}

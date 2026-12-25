using System.Runtime.InteropServices;

namespace ManagedBass.Fx;

/// <summary>
/// Parameters for Distortion Effect.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public class DistortionParameters : IEffectParameter
{
	/// <summary>
	/// Distortion Drive (0...5).
	/// </summary>
	public float fDrive;

	/// <summary>
	/// Dry (unaffected) signal mix (-5...+5).
	/// </summary>
	public float fDryMix = 5f;

	/// <summary>
	/// Wet (affected) signal mix (-5...+5).
	/// </summary>
	public float fWetMix = 0.1f;

	/// <summary>
	/// Feedback (-1...+1).
	/// </summary>
	public float fFeedback;

	/// <summary>
	/// Distortion volume (0...+2).
	/// </summary>
	public float fVolume = 0.3f;

	/// <summary>
	/// A <see cref="T:ManagedBass.FXChannelFlags" /> flag to define on which channels to apply the effect. Default: <see cref="F:ManagedBass.FXChannelFlags.All" />
	/// </summary>
	public FXChannelFlags lChannel = (FXChannelFlags)(-1);

	/// <summary>
	/// Gets the <see cref="T:ManagedBass.EffectType" />.
	/// </summary>
	public EffectType FXType => (EffectType)65552;

	public DistortionParameters()
	{
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
	}
}

using System.Runtime.InteropServices;

namespace ManagedBass.Fx;

/// <summary>
/// Parameters for Phaser Effect.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public class PhaserParameters : IEffectParameter
{
	/// <summary>
	/// Dry (unaffected) signal mix (-2...+2). Default = 0.
	/// </summary>
	public float fDryMix = 0.999f;

	/// <summary>
	/// Wet (affected) signal mix (-2...+2). Default = 0.
	/// </summary>
	public float fWetMix = 0.999f;

	/// <summary>
	/// Feedback (-1...+1). Default = 0.
	/// </summary>
	public float fFeedback;

	/// <summary>
	/// Rate of sweep in cycles per second (0&lt;...&lt;10). Default = 0.
	/// </summary>
	public float fRate = 1f;

	/// <summary>
	/// Sweep range inoctaves (0&lt;...&lt;10). Default = 0.
	/// </summary>
	public float fRange = 4.3f;

	/// <summary>
	/// Base frequency of sweep range (0&lt;...1000). Default = 0.
	/// </summary>
	public float fFreq = 50f;

	/// <summary>
	/// A <see cref="T:ManagedBass.FXChannelFlags" /> flag to define on which channels to apply the effect. Default: <see cref="F:ManagedBass.FXChannelFlags.All" />
	/// </summary>
	public FXChannelFlags lChannel = (FXChannelFlags)(-1);

	/// <summary>
	/// Gets the <see cref="T:ManagedBass.EffectType" />.
	/// </summary>
	public EffectType FXType => (EffectType)65547;

	public PhaserParameters()
	{
		//IL_0039: Unknown result type (might be due to invalid IL or missing references)
	}
}

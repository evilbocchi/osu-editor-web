using System.Runtime.InteropServices;

namespace ManagedBass.Fx;

/// <summary>
/// Parameters for AutoWah Effect.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public class AutoWahParameters : IEffectParameter
{
	/// <summary>
	/// Dry (unaffected) signal mix (-2...+2). Default = 0.5.
	/// </summary>
	public float fDryMix = 0.5f;

	/// <summary>
	/// Wet (affected) signal mix (-2...+2). Default = 1.5.
	/// </summary>
	public float fWetMix = 1.5f;

	/// <summary>
	/// Feedback (-1...+1). Default = 0.5.
	/// </summary>
	public float fFeedback = 0.5f;

	/// <summary>
	/// Rate of sweep in cycles per second (0&lt;...&lt;10). Default = 2.
	/// </summary>
	public float fRate = 2f;

	/// <summary>
	/// Sweep range in octaves (0&lt;...&lt;10). Default = 4.3.
	/// </summary>
	public float fRange = 4.3f;

	/// <summary>
	/// Base frequency of sweep range (0&lt;...1000). Default = 50.
	/// </summary>
	public float fFreq = 50f;

	/// <summary>
	/// A <see cref="T:ManagedBass.FXChannelFlags" /> flag to define on which channels to apply the effect. Default: <see cref="F:ManagedBass.FXChannelFlags.All" />
	/// </summary>
	public FXChannelFlags lChannel = (FXChannelFlags)(-1);

	/// <summary>
	/// Gets the <see cref="T:ManagedBass.EffectType" />.
	/// </summary>
	public EffectType FXType => (EffectType)65545;

	public AutoWahParameters()
	{
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
	}
}

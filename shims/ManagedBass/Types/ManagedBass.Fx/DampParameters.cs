using System.Runtime.InteropServices;

namespace ManagedBass.Fx;

/// <summary>
/// Parameters for Damp Effect.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public class DampParameters : IEffectParameter
{
	/// <summary>
	/// Target volume level (0&lt;...1, linear).
	/// </summary>
	public float fTarget = 1f;

	/// <summary>
	/// Quiet volume level (0...1, linear). 
	/// </summary>
	public float fQuiet;

	/// <summary>
	/// Amplification adjustment rate (0...1, linear).
	/// </summary>
	public float fRate;

	/// <summary>
	/// Amplification level (0...1...n, linear). 
	/// </summary>
	public float fGain;

	/// <summary>
	/// Delay in seconds before increasing level (0...n, linear).
	/// </summary>
	public float fDelay;

	/// <summary>
	/// A <see cref="T:ManagedBass.FXChannelFlags" /> flag to define on which channels to apply the effect. Default: <see cref="F:ManagedBass.FXChannelFlags.All" />
	/// </summary>
	public FXChannelFlags lChannel = (FXChannelFlags)(-1);

	/// <summary>
	/// Gets the <see cref="T:ManagedBass.EffectType" />.
	/// </summary>
	public EffectType FXType => (EffectType)65544;

	public DampParameters()
	{
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
	}
}

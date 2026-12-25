using System.Runtime.InteropServices;

namespace ManagedBass.Fx;

/// <summary>
/// Parameters for Rotate Effect.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public class RotateParameters : IEffectParameter
{
	/// <summary>
	/// Rotation rate/speed in Hz (A negative rate can be used for reverse direction).
	/// </summary>
	public float fRate;

	/// <summary>
	/// A <see cref="T:ManagedBass.FXChannelFlags" /> flag to define on which channels to apply the effect. Default: <see cref="F:ManagedBass.FXChannelFlags.All" />
	/// </summary>
	public FXChannelFlags lChannel = (FXChannelFlags)(-1);

	/// <summary>
	/// Gets the <see cref="T:ManagedBass.EffectType" />.
	/// </summary>
	public EffectType FXType => (EffectType)65536;

	public RotateParameters()
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
	}
}

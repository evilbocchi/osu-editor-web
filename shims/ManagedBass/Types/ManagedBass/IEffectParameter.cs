namespace ManagedBass;

/// <summary>
/// Parameters for an Effect.
/// </summary>
public interface IEffectParameter
{
	/// <summary>
	/// Gets the <see cref="T:ManagedBass.EffectType" />.
	/// </summary>
	EffectType FXType { get; }
}

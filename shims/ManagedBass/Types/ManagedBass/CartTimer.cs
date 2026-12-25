using System.Runtime.InteropServices;

namespace ManagedBass;

/// <summary>
/// BWF CART Timer structure.
/// </summary>
[StructLayout((LayoutKind)0)]
public class CartTimer
{
	/// <summary>
	/// Usage
	/// </summary>
	public int Usage;

	/// <summary>
	/// Value
	/// </summary>
	public int Value;
}

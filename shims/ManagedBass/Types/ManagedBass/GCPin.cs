using System;
using System.Runtime.InteropServices;

namespace ManagedBass;

/// <summary>
/// Wrapper for pinned allocation using <see cref="T:System.Runtime.InteropServices.GCHandle" />.
/// </summary>
public class GCPin : global::System.IDisposable
{
	private GCHandle _gcHandle;

	/// <summary>
	/// <see cref="T:System.IntPtr" /> to pinned resource.
	/// </summary>
	public global::System.IntPtr Pointer => _gcHandle.AddrOfPinnedObject();

	/// <summary>
	/// Creates a new instance of <see cref="T:ManagedBass.GCPin" />.
	/// </summary>
	public GCPin(object Item)
	{
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		_gcHandle = GCHandle.Alloc(Item, (GCHandleType)3);
	}

	/// <summary>
	/// Create Stream Helper method.
	/// </summary>
	/// <param name="Function">The Stream Creation function.</param>
	/// <param name="Memory">The <see cref="T:System.Object" /> to pin and pass to <paramref name="Function" />.</param>
	/// <returns>The Handle returned by <paramref name="Function" />.</returns>
	public static int CreateStreamHelper(Func<global::System.IntPtr, int> Function, object Memory)
	{
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		GCHandle GCPin = GCHandle.Alloc(Memory, (GCHandleType)3);
		int num = Function.Invoke(GCPin.AddrOfPinnedObject());
		if (num == 0)
		{
			GCPin.Free();
		}
		else
		{
			Bass.ChannelSetSync(num, SyncFlags.Free, 0L, (int a, int b, int c, global::System.IntPtr d) =>
			{
				GCPin.Free();
			}, (global::System.IntPtr)0);
		}
		return num;
	}

	/// <summary>
	/// Frees the pinned resource.
	/// </summary>
	public void Dispose()
	{
		_gcHandle.Free();
	}
}

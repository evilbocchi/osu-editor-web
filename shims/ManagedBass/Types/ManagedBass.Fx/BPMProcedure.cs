using System;

namespace ManagedBass.Fx;

/// <summary>
/// User defined callback function, to auto get the BPM after each period of time in seconds.
/// </summary>
/// <param name="Channel">Handle that the <see cref="M:ManagedBass.Fx.BassFx.BPMCallbackSet(System.Int32,ManagedBass.Fx.BPMProcedure,System.Double,System.Int32,ManagedBass.BassFlags,System.IntPtr)" /> applies to.</param>
/// <param name="BPM">The new original bpm value.</param>
/// <param name="User">The user instance data given when <see cref="M:ManagedBass.Fx.BassFx.BPMCallbackSet(System.Int32,ManagedBass.Fx.BPMProcedure,System.Double,System.Int32,ManagedBass.BassFlags,System.IntPtr)" /> was called.</param>
public delegate void BPMProcedure(int Channel, float BPM, IntPtr User);

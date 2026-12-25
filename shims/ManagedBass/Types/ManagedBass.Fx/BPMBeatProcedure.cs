using System;

namespace ManagedBass.Fx;

/// <summary>
/// User defined callback function, to get the Beat position in seconds.
/// </summary>
/// <param name="Channel">Handle that the <see cref="M:ManagedBass.Fx.BassFx.BPMBeatCallbackSet(System.Int32,ManagedBass.Fx.BPMBeatProcedure,System.IntPtr)" /> or <see cref="M:ManagedBass.Fx.BassFx.BPMBeatDecodeGet(System.Int32,System.Double,System.Double,ManagedBass.BassFlags,ManagedBass.Fx.BPMBeatProcedure,System.IntPtr)" /> has applied to.</param>
/// <param name="BeatPosition">The exact beat position in seconds.</param>
/// <param name="User">The user instance data given when <see cref="M:ManagedBass.Fx.BassFx.BPMBeatCallbackSet(System.Int32,ManagedBass.Fx.BPMBeatProcedure,System.IntPtr)" /> or <see cref="M:ManagedBass.Fx.BassFx.BPMBeatDecodeGet(System.Int32,System.Double,System.Double,ManagedBass.BassFlags,ManagedBass.Fx.BPMBeatProcedure,System.IntPtr)" /> was called.</param>
public delegate void BPMBeatProcedure(int Channel, double BeatPosition, IntPtr User);

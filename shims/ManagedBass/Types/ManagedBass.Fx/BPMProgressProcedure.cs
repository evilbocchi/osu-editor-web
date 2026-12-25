using System;

namespace ManagedBass.Fx;

/// <summary>
/// User defined callback function, to get the bpm detection process in percents.
/// </summary>
/// <param name="Channel">Channel that the <see cref="M:ManagedBass.Fx.BassFx.BPMDecodeGet(System.Int32,System.Double,System.Double,System.Int32,ManagedBass.BassFlags,ManagedBass.Fx.BPMProgressProcedure,System.IntPtr)" /> applies to.</param>
/// <param name="Percent">The progress of the process in percent (0%..100%).</param>
/// <param name="User">The user instance data given when <see cref="M:ManagedBass.Fx.BassFx.BPMDecodeGet(System.Int32,System.Double,System.Double,System.Int32,ManagedBass.BassFlags,ManagedBass.Fx.BPMProgressProcedure,System.IntPtr)" /> was called.</param>
public delegate void BPMProgressProcedure(int Channel, float Percent, IntPtr User);

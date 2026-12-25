using System;

namespace ManagedBass;

/// <summary>
/// User defined synchronizer callback function (see <see cref="M:ManagedBass.Bass.ChannelSetSync(System.Int32,ManagedBass.SyncFlags,System.Int64,ManagedBass.SyncProcedure,System.IntPtr)" /> for details).
/// </summary>
/// <param name="Handle">The sync Handle that has occured (as returned by <see cref="M:ManagedBass.Bass.ChannelSetSync(System.Int32,ManagedBass.SyncFlags,System.Int64,ManagedBass.SyncProcedure,System.IntPtr)" />).</param>
/// <param name="Channel">The channel that the sync occured on.</param>
/// <param name="Data">Additional data associated with the sync's occurance.</param>
/// <param name="User">The User instance data given when <see cref="M:ManagedBass.Bass.ChannelSetSync(System.Int32,ManagedBass.SyncFlags,System.Int64,ManagedBass.SyncProcedure,System.IntPtr)" /> was called.</param>
/// <remarks>
/// <para>
/// BASS creates a single thread dedicated to executing sync callback functions, so a callback function should be quick as other syncs cannot be processed until it has finished.
/// Attribute slides (<see cref="M:ManagedBass.Bass.ChannelSlideAttribute(System.Int32,ManagedBass.ChannelAttribute,System.Single,System.Int32,System.Boolean)" />) are also performed by the sync thread, so are also affected if a sync callback takes a long time.</para>
/// <para>"Mixtime" syncs <see cref="F:ManagedBass.SyncFlags.Mixtime" /> are not executed in the sync thread, but immediately in whichever thread triggers them.
/// In most cases that will be an update thread, and so the same restrictions that apply to stream callbacks (<see cref="T:ManagedBass.StreamProcedure" />) also apply here.</para>
/// <para>
/// <see cref="M:ManagedBass.Bass.ChannelSetPosition(System.Int32,System.Int64,ManagedBass.PositionFlags)" /> can be used in a mixtime sync to implement custom looping,
/// eg. set a <see cref="F:ManagedBass.SyncFlags.Position" /> sync at the loop end position and seek to the loop start position in the callback.
/// </para>
/// </remarks>
public delegate void SyncProcedure(int Handle, int Channel, int Data, global::System.IntPtr User);

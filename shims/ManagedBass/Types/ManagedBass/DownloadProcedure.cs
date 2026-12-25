using System;

namespace ManagedBass;

/// <summary>
/// Internet stream download callback function (to be used with <see cref="M:ManagedBass.Bass.CreateStream(System.String,System.Int32,ManagedBass.BassFlags,ManagedBass.DownloadProcedure,System.IntPtr)" />).
/// </summary>
/// <param name="Buffer">The pointer to the Buffer containing the downloaded data... <see cref="F:System.IntPtr.Zero" /> = finished downloading.</param>
/// <param name="Length">The number of bytes in the Buffer... 0 = HTTP or ICY tags.</param>
/// <param name="User">The User instance data given when <see cref="M:ManagedBass.Bass.CreateStream(System.String,System.Int32,ManagedBass.BassFlags,ManagedBass.DownloadProcedure,System.IntPtr)" /> was called.</param>
/// <remarks>
/// <para>
/// The callback will be called before the <see cref="M:ManagedBass.Bass.CreateStream(System.String,System.Int32,ManagedBass.BassFlags,ManagedBass.DownloadProcedure,System.IntPtr)" /> call returns (if it's successful), with the initial downloaded data.
/// So any initialization (eg. creating the file if writing to disk) needs to be done either before the call, or in the callback function.
/// </para>
/// <para>
/// When the <see cref="F:ManagedBass.BassFlags.StreamStatus" /> flag is specified in the <see cref="M:ManagedBass.Bass.CreateStream(System.String,System.Int32,ManagedBass.BassFlags,ManagedBass.DownloadProcedure,System.IntPtr)" /> call,
/// HTTP and ICY tags may be passed to the callback during connection, before any stream data is received.
/// The tags are given exactly as would be returned by <see cref="M:ManagedBass.Bass.ChannelGetTags(System.Int32,ManagedBass.TagType)" />.
/// You can destinguish between HTTP and ICY tags by checking what the first string starts with ("HTTP" or "ICY").
/// </para>
/// <para>
/// A download callback function could be used in conjunction with a <see cref="F:ManagedBass.SyncFlags.MetadataReceived" /> sync set via <see cref="M:ManagedBass.Bass.ChannelSetSync(System.Int32,ManagedBass.SyncFlags,System.Int64,ManagedBass.SyncProcedure,System.IntPtr)" />,
/// to save individual tracks to disk from a Shoutcast stream.
/// </para>
/// </remarks>
public delegate void DownloadProcedure(global::System.IntPtr Buffer, int Length, global::System.IntPtr User);

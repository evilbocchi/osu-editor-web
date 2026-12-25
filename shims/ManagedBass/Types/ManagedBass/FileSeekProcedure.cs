using System;

namespace ManagedBass;

/// <summary>
/// User file stream seek callback function (to be used with <see cref="T:ManagedBass.FileProcedures" />).
/// </summary>
/// <param name="Offset">Position in bytes to seek to.</param>
/// <param name="User">The User instance data given when <see cref="M:ManagedBass.Bass.CreateStream(ManagedBass.StreamSystem,ManagedBass.BassFlags,ManagedBass.FileProcedures,System.IntPtr)" /> was called.</param>
/// <returns><see langword="true" /> if successful, else <see langword="false" />.</returns>
public delegate bool FileSeekProcedure(long Offset, global::System.IntPtr User);

using System;

namespace ManagedBass;

/// <summary>
/// User file stream close callback function (to be used with <see cref="T:ManagedBass.FileProcedures" />).
/// </summary>
/// <param name="User">The User instance data given when <see cref="M:ManagedBass.Bass.CreateStream(ManagedBass.StreamSystem,ManagedBass.BassFlags,ManagedBass.FileProcedures,System.IntPtr)" /> was called.</param>
/// <remarks>With a buffered file stream, this function is called as soon as reading reaches the end of the file.
/// If the stream is freed before then, this function could be called while its <see cref="T:ManagedBass.FileReadProcedure" /> function is in progress.
/// If that happens, the <see cref="T:ManagedBass.FileReadProcedure" /> function call should be immediately cancelled.
/// </remarks>
public delegate void FileCloseProcedure(global::System.IntPtr User);

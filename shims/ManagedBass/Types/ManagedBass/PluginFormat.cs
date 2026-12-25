using System;
using System.Runtime.InteropServices;

namespace ManagedBass;

/// <summary>
/// Used with <see cref="M:ManagedBass.Bass.PluginGetInfo(System.Int32)" /> to retrieve information on the supported plugin formats.
/// </summary>
/// <remarks>
/// The plugin information does not change, so the returned pointer remains valid for as long as the plugin is loaded.
/// <para>
/// The extension filter is for information only.
/// A plugin will check the file contents rather than file extension, to verify that it is a supported format.
/// </para>
/// </remarks>
public struct PluginFormat
{
	private ChannelType ctype;

	private global::System.IntPtr name;

	private global::System.IntPtr exts;

	/// <summary>
	/// The channel Type, as would appear in the <see cref="T:ManagedBass.ChannelInfo" /> structure.
	/// </summary>
	public ChannelType ChannelType => ctype;

	/// <summary>
	/// The Format description or name.
	/// </summary>
	public string Name
	{
		get
		{
			if (!(name == global::System.IntPtr.Zero))
			{
				return Marshal.PtrToStringAnsi(name);
			}
			return null;
		}
	}

	/// <summary>
	/// File extension filter, in the form of "*.ext1;*.ext2;etc...".
	/// </summary>
	/// <remarks>
	/// The extension filter is for information only.
	/// A plugin will check the file contents rather than file extension, to verify that it is a supported format.
	/// </remarks>
	public string FileExtensions
	{
		get
		{
			if (!(exts == global::System.IntPtr.Zero))
			{
				return Marshal.PtrToStringAnsi(exts);
			}
			return null;
		}
	}
}

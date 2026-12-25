using System;

namespace ManagedBass;

/// <summary>
/// Channel Type flags to be used with <see cref="T:ManagedBass.ChannelInfo" /> (see also <see cref="M:ManagedBass.Bass.ChannelGetInfo(System.Int32,ManagedBass.ChannelInfo@)" />).
/// </summary>
[Flags]
public enum ChannelType
{
	/// <summary>
	/// Unknown channel format.
	/// </summary>
	Unknown = 0,
	/// <summary>
	/// Sample channel. (HCHANNEL)
	/// </summary>
	Sample = 1,
	/// <summary>
	/// Recording channel. (HRECORD)
	/// </summary>
	Recording = 2,
	/// <summary>
	/// MO3 format music.
	/// </summary>
	MO3 = 0x100,
	/// <summary>
	/// ZXTune.
	/// </summary>
	ZXTune = -820183040,
	/// <summary>
	/// User sample stream.
	/// This can also be used as a flag to test if the channel is any kind of HSTREAM.
	/// </summary>
	Stream = 0x10000,
	/// <summary>
	/// OGG format stream.
	/// </summary>
	OGG = Recording | Stream,
	/// <summary>
	/// MP1 format stream.
	/// </summary>
	MP1 = OGG | Sample,
	/// <summary>
	/// MP2 format stream.
	/// </summary>
	MP2 = 0x10004,
	/// <summary>
	/// MP3 format stream.
	/// </summary>
	MP3 = MP2 | Sample,
	/// <summary>
	/// WAV format stream.
	/// </summary>
	AIFF = 0x10006,
	/// <summary>
	/// CoreAudio codec stream. Additional information is avaliable via the <see cref="F:ManagedBass.TagType.CoreAudioCodec" /> tag (iOS and Mac).
	/// </summary>
	CA = 0x10007,
	/// <summary>
	/// Media Foundation codec stream. Additional information is avaliable via the <see cref="F:ManagedBass.TagType.MF" /> tag.
	/// </summary>
	MF = 0x10008,
	/// <summary>
	/// Audio-CD, CDA
	/// </summary>
	CD = 0x10200,
	/// <summary>
	/// WMA format stream.
	/// </summary>
	WMA = CD | MO3,
	/// <summary>
	/// MP3 over WMA format stream.
	/// </summary>
	WMA_MP3 = WMA | Sample,
	/// <summary>
	/// Winamp Input format stream.
	/// </summary>
	WINAMP = 0x10400,
	/// <summary>
	/// WavPack Lossless format stream.
	/// </summary>
	WV = WINAMP | MO3,
	/// <summary>
	/// WavPack Hybrid Lossless format stream.
	/// </summary>
	WV_H = WV | Sample,
	/// <summary>
	/// WavPack Lossy format stream.
	/// </summary>
	WV_L = WV | Recording,
	/// <summary>
	/// WavPack Hybrid Lossy format stream.
	/// </summary>
	WV_LH = WV_H | Recording,
	/// <summary>
	/// Optimfrog format stream.
	/// </summary>
	OFR = 0x10600,
	/// <summary>
	/// APE format stream.
	/// </summary>
	APE = 0x10700,
	/// <summary>
	/// BassMix mixer stream.
	/// </summary>
	Mixer = 0x10800,
	/// <summary>
	/// BassMix splitter stream.
	/// </summary>
	Split = Mixer | Sample,
	/// <summary>
	/// FLAC format stream.
	/// </summary>
	FLAC = Mixer | MO3,
	/// <summary>
	/// FLAC OGG format stream.
	/// </summary>
	FLAC_OGG = Split | MO3,
	/// <summary>
	/// MPC format stream.
	/// </summary>
	MPC = 0x10A00,
	/// <summary>
	/// AAC format stream.
	/// </summary>
	AAC = 0x10B00,
	/// <summary>
	/// MP4 format stream.
	/// </summary>
	MP4 = 0x10B01,
	/// <summary>
	/// Speex format stream.
	/// </summary>
	SPX = 0x10C00,
	/// <summary>
	/// MIDI sound format stream.
	/// </summary>
	MIDI = 0x10D00,
	/// <summary>
	/// Apple Lossless (ALAC) format stream.
	/// </summary>
	ALAC = 0x10E00,
	/// <summary>
	/// TTA format stream.
	/// </summary>
	TTA = 0x10F00,
	/// <summary>
	/// AC3 format stream.
	/// </summary>
	AC3 = 0x11000,
	/// <summary>
	/// Video format stream.
	/// </summary>
	Video = AC3 | MO3,
	/// <summary>
	/// Opus format stream.
	/// </summary>
	OPUS = 0x11200,
	/// <summary>
	/// Direct Stream Digital (DSD) format stream.
	/// </summary>
	DSD = 0x11700,
	/// <summary>
	/// ADX format stream.
	/// <para>
	/// ADX is a lossy proprietary audio storage and compression format developed
	/// by CRI Middleware specifically for use in video games, it is derived from ADPCM.
	/// </para>
	/// </summary>
	ADX = 0x1F000,
	/// <summary>
	/// AIX format stream.
	/// Only for ADX of all versions (with AIXP support).
	/// </summary>
	AIX = ADX | Sample,
	/// <summary>
	/// BassFx tempo stream.
	/// </summary>
	Tempo = 0x1F200,
	/// <summary>
	/// BassFx reverse stream.
	/// </summary>
	Reverse = 0x1F201,
	/// <summary>
	/// MOD format music.
	/// This can also be used as a flag to test if the channel is any kind of HMusic.
	/// </summary>
	MOD = 0x20000,
	/// <summary>
	/// MTM format music.
	/// </summary>
	MTM = Sample | MOD,
	/// <summary>
	/// S3M format music.
	/// </summary>
	S3M = Recording | MOD,
	/// <summary>
	/// XM format music.
	/// </summary>
	XM = MTM | Recording,
	/// <summary>
	/// IT format music.
	/// </summary>
	IT = 0x20004,
	/// <summary>
	/// Wave format stream, LoWord = codec.
	/// </summary>
	Wave = 0x40000,
	/// <summary>
	/// Wave format stream, PCM 16-bit.
	/// </summary>
	WavePCM = Sample | Stream | Wave,
	/// <summary>
	/// Wave format stream, Float 32-bit.
	/// </summary>
	WaveFloat = MP1 | Wave,
	/// <summary>
	/// Dummy stream.
	/// </summary>
	Dummy = 0x18000,
	/// <summary>
	/// Device mix stream.
	/// </summary>
	Device = 0x18001
}

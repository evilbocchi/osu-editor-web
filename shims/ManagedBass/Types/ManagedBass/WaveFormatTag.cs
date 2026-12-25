namespace ManagedBass;

/// <summary>
/// Wave Format Encoding
/// </summary>
public enum WaveFormatTag : short
{
	/// <summary>
	/// Wave Format Extensible, Microsoft Corporation
	/// </summary>
	Extensible = -2,
	/// <summary>
	/// Unknown, Microsoft Corporation
	/// </summary>
	Unknown = 0,
	/// <summary>
	/// PCM, Microsoft Corporation
	/// </summary>
	Pcm = 1,
	/// <summary>
	/// ADPCM, Microsoft Corporation
	/// </summary>
	Adpcm = 2,
	/// <summary>
	/// IEEE Float, Microsoft Corporation
	/// </summary>
	IeeeFloat = 3,
	/// <summary>
	/// VSELP, Compaq Computer Corp.
	/// </summary>
	Vselp = 4,
	/// <summary>
	/// IBM CVSD, IBM Corporation
	/// </summary>
	IbmCvsd = 5,
	/// <summary>
	/// ALAW, Microsoft Corporation
	/// </summary>
	ALaw = 6,
	/// <summary>
	/// MULAW, Microsoft Corporation
	/// </summary>
	MuLaw = 7,
	/// <summary>
	/// DTS, Microsoft Corporation
	/// </summary>
	Dts = 8,
	/// <summary>
	/// DRM, Microsoft Corporation
	/// </summary>
	Drm = 9,
	/// <summary>
	/// WMA VOICE 9
	/// </summary>
	WmaVoice9 = 10,
	/// <summary>
	/// OKI ADPCM, OKI
	/// </summary>
	OkiAdpcm = 16,
	/// <summary>
	/// DVI ADPCM, Intel Corporation
	/// </summary>
	DviAdpcm = 17,
	/// <summary>
	/// IMA ADPCM, Intel Corporation
	/// </summary>
	ImaAdpcm = DviAdpcm,
	/// <summary>
	/// MEDIASPACE ADPCM, Videologic
	/// </summary>
	MediaspaceAdpcm = 18,
	/// <summary>
	/// SIERRA ADPCM, Sierra Semiconductor Corp
	/// </summary>
	SierraAdpcm = 19,
	/// <summary>
	/// G723 ADPCM, Antex Electronics Corporation
	/// </summary>
	G723Adpcm = 20,
	/// <summary>
	/// DIGISTD, DSP Solutions, Inc.
	/// </summary>
	DigiStd = 21,
	/// <summary>
	/// DIGIFIX, DSP Solutions, Inc.
	/// </summary>
	DigiFix = 22,
	/// <summary>
	/// DIALOGIC OKI ADPCM, Dialogic Corporation
	/// </summary>
	DialogicOkiAdpcm = 23,
	/// <summary>
	/// MEDIAVISION ADPCM, Media Vision, Inc.
	/// </summary>
	MediaVisionAdpcm = 24,
	/// <summary>
	/// CU CODEC, Hewlett-Packard Company
	/// </summary>
	CUCodec = 25,
	/// <summary>
	/// YAMAHA ADPCM, Yamaha Corporation of America
	/// </summary>
	YamahaAdpcm = 32,
	/// <summary>
	/// SONARC, Speech Compression
	/// </summary>
	SonarC = 33,
	/// <summary>
	/// DSPGROUP TRUESPEECH, DSP Group, Inc
	/// </summary>
	DspGroupTrueSpeech = 34,
	/// <summary>
	/// ECHOSC1, Echo Speech Corporation
	/// </summary>
	EchoSpeechCorporation1 = 35,
	/// <summary>
	/// AUDIOFILE AF36, Virtual Music, Inc.
	/// </summary>
	AudioFileAf36 = 36,
	/// <summary>
	/// APTX, Audio Processing Technology
	/// </summary>
	Aptx = 37,
	/// <summary>
	/// AUDIOFILE AF10, Virtual Music, Inc.
	/// </summary>
	AudioFileAf10 = 38,
	/// <summary>
	/// PROSODY 1612, Aculab plc
	/// </summary>
	Prosody1612 = 39,
	/// <summary>
	/// LRC, Merging Technologies S.A.
	/// </summary>
	Lrc = 40,
	/// <summary>
	/// DOLBY AC2, Dolby Laboratories
	/// </summary>
	DolbyAc2 = 48,
	/// <summary>
	/// GSM610, Microsoft Corporation
	/// </summary>
	Gsm610 = 49,
	/// <summary>
	/// MSNAUDIO, Microsoft Corporation
	/// </summary>
	MsnAudio = 50,
	/// <summary>
	/// ANTEX ADPCME, Antex Electronics Corporation
	/// </summary>
	AntexAdpcme = 51,
	/// <summary>
	/// CONTROL RES VQLPC, Control Resources Limited
	/// </summary>
	ControlResVqlpc = 52,
	/// <summary>
	/// DIGIREAL, DSP Solutions, Inc.
	/// </summary>
	DigiReal = 53,
	/// <summary>
	/// DIGIADPCM, DSP Solutions, Inc.
	/// </summary>
	DigiAdpcm = 54,
	/// <summary>
	/// CONTROL RES CR10, Control Resources Limited
	/// </summary>
	ControlResCr10 = 55,
	/// <summary>
	/// Natural MicroSystems
	/// </summary>
	NMS_VBXADPCM = 56,
	/// <summary>
	/// Crystal Semiconductor IMA ADPCM
	/// </summary>
	CS_IMAADPCM = 57,
	/// <summary>
	/// Echo Speech Corporation
	/// </summary>
	ECHOSC3 = 58,
	/// <summary>
	/// Rockwell International
	/// </summary>
	ROCKWELL_ADPCM = 59,
	/// <summary>
	/// Rockwell International
	/// </summary>
	ROCKWELL_DIGITALK = 60,
	/// <summary>
	/// Xebec Multimedia Solutions Limited
	/// </summary>
	XEBEC = 61,
	/// <summary>
	/// Antex Electronics Corporation
	/// </summary>
	G721_ADPCM = 64,
	/// <summary>
	/// Antex Electronics Corporation
	/// </summary>
	G728_CELP = 65,
	/// <summary>
	/// Microsoft Corporation
	/// </summary>
	MSG723 = 66,
	/// <summary>
	/// MPEG, Microsoft Corporation
	/// </summary>
	Mpeg = 80,
	/// <summary>
	/// InSoft, Inc.
	/// </summary>
	RT24 = 82,
	/// <summary>
	/// InSoft, Inc.
	/// </summary>
	PAC = 83,
	/// <summary>
	/// MPEGLAYER3, ISO/MPEG Layer3 Format Tag
	/// </summary>
	Mp3 = 85,
	/// <summary>
	/// Lucent Technologies
	/// </summary>
	LUCENT_G723 = 89,
	/// <summary>
	/// Cirrus Logic
	/// </summary>
	CIRRUS = 96,
	/// <summary>
	/// ESS Technology 
	/// </summary>
	ESPCM = 97,
	/// <summary>
	/// Voxware Inc
	/// </summary>
	VOXWARE = 98,
	/// <summary>
	/// Canopus, co., Ltd.
	/// </summary>
	CANOPUS_ATRAC = 99,
	/// <summary>
	/// APICOM
	/// </summary>
	G726_ADPCM = 100,
	/// <summary>
	/// APICOM
	/// </summary>
	G722_ADPCM = 101,
	/// <summary>
	/// Microsoft Corporation
	/// </summary>
	DSAT_DISPLAY = 103,
	/// <summary>
	/// Voxware Inc
	/// </summary>
	VOXWARE_BYTE_ALIGNED = 105,
	/// <summary>
	/// Voxware Inc
	/// </summary>
	VOXWARE_AC8 = 112,
	/// <summary>
	/// Voxware Inc
	/// </summary>
	VOXWARE_AC10 = 113,
	/// <summary>
	/// Voxware Inc
	/// </summary>
	VOXWARE_AC16 = 114,
	/// <summary>
	/// Voxware Inc
	/// </summary>
	VOXWARE_AC20 = 115,
	/// <summary>
	/// Voxware Inc
	/// </summary>
	VOXWARE_RT24 = 116,
	/// <summary>
	/// Voxware Inc
	/// </summary>
	VOXWARE_RT29 = 117,
	/// <summary>
	/// Voxware Inc
	/// </summary>
	VOXWARE_RT29HW = 118,
	/// <summary>
	/// Voxware Inc
	/// </summary>
	VOXWARE_VR12 = 119,
	/// <summary>
	/// Voxware Inc
	/// </summary>
	VOXWARE_VR18 = 120,
	/// <summary>
	/// Voxware Inc
	/// </summary>
	VOXWARE_TQ40 = 121,
	/// <summary>
	/// Softsound, Ltd.
	/// </summary>
	SOFTSOUND = 128,
	/// <summary>
	/// Voxware Inc
	/// </summary>
	VOXWARE_TQ60 = 129,
	/// <summary>
	/// Microsoft Corporation
	/// </summary>
	MSRT24 = 130,
	/// <summary>
	/// AT&amp;T Labs, Inc.
	/// </summary>
	G729A = 131,
	/// <summary></summary>
	MVI_MVI2 = 132,
	/// <summary></summary>
	DF_G726 = 133,
	/// <summary></summary>
	DF_GSM610 = 134,
	/// <summary></summary>
	ISIAUDIO = 136,
	/// <summary></summary>
	ONLIVE = 137,
	/// <summary></summary>
	SBC24 = 145,
	/// <summary></summary>
	DOLBY_AC3_SPDIF = 146,
	/// <summary></summary>
	MEDIASONIC_G723 = 147,
	/// <summary></summary>
	PROSODY_8KBPS = 148,
	/// <summary></summary>
	ZYXEL_ADPCM = 151,
	/// <summary></summary>
	PHILIPS_LPCBB = 152,
	/// <summary></summary>
	PACKED = 153,
	/// <summary></summary>
	MALDEN_PHONYTALK = 160,
	/// <summary>
	/// WAVE_FORMAT_GSM
	/// </summary>
	Gsm = 161,
	/// <summary>
	/// WAVE_FORMAT_G729
	/// </summary>
	G729 = 162,
	/// <summary>
	/// WAVE_FORMAT_G723
	/// </summary>
	G723 = 163,
	/// <summary>
	/// WAVE_FORMAT_ACELP
	/// </summary>
	Acelp = 164,
	/// <summary>
	/// WAVE_FORMAT_RAW_AAC1
	/// </summary>
	RawAac = 255,
	/// <summary></summary>
	RHETOREX_ADPCM = 256,
	/// <summary></summary>
	IRAT = 257,
	/// <summary></summary>
	VIVO_G723 = 273,
	/// <summary></summary>
	VIVO_SIREN = 274,
	/// <summary></summary>
	DIGITAL_G723 = 291,
	/// <summary></summary>
	SANYO_LD_ADPCM = 293,
	/// <summary></summary>
	SIPROLAB_ACEPLNET = 304,
	/// <summary></summary>
	SIPROLAB_ACELP4800 = 305,
	/// <summary></summary>
	SIPROLAB_ACELP8V3 = 306,
	/// <summary></summary>
	SIPROLAB_G729 = 307,
	/// <summary></summary>
	SIPROLAB_G729A = 308,
	/// <summary></summary>
	SIPROLAB_KELVIN = 309,
	/// <summary></summary>
	G726ADPCM = 320,
	/// <summary></summary>
	QUALCOMM_PUREVOICE = 336,
	/// <summary></summary>
	QUALCOMM_HALFRATE = 337,
	/// <summary></summary>
	TUBGSM = 341,
	/// <summary></summary>
	MSAUDIO1 = 352,
	/// <summary>
	/// Windows Media Audio, WAVE_FORMAT_WMAUDIO2, Microsoft Corporation
	/// </summary>
	WMA = 353,
	/// <summary>
	/// Windows Media Audio Professional WAVE_FORMAT_WMAUDIO3, Microsoft Corporation
	/// </summary>
	WMAProfessional = 354,
	/// <summary>
	/// Windows Media Audio Lossless, WAVE_FORMAT_WMAUDIO_LOSSLESS
	/// </summary>
	WMALosseless = 355,
	/// <summary>
	/// Windows Media Audio Professional over SPDIF WAVE_FORMAT_WMASPDIF (0x0164)
	/// </summary>
	WMA_SPDIF = 356,
	/// <summary></summary>
	UNISYS_NAP_ADPCM = 368,
	/// <summary></summary>
	UNISYS_NAP_ULAW = 369,
	/// <summary></summary>
	UNISYS_NAP_ALAW = 370,
	/// <summary></summary>
	UNISYS_NAP_16K = 371,
	/// <summary></summary>
	CREATIVE_ADPCM = 512,
	/// <summary></summary>
	CREATIVE_FASTSPEECH8 = 514,
	/// <summary></summary>
	CREATIVE_FASTSPEECH10 = 515,
	/// <summary></summary>
	UHER_ADPCM = 528,
	/// <summary></summary>
	QUARTERDECK = 544,
	/// <summary></summary>
	ILINK_VC = 560,
	/// <summary></summary>
	RAW_SPORT = 576,
	/// <summary></summary>
	ESST_AC3 = 577,
	/// <summary></summary>
	IPI_HSX = 592,
	/// <summary></summary>
	IPI_RPELP = 593,
	/// <summary></summary>
	CS2 = 608,
	/// <summary></summary>
	SONY_SCX = 624,
	/// <summary></summary>
	FM_TOWNS_SND = 768,
	/// <summary></summary>
	BTV_DIGITAL = 1024,
	/// <summary></summary>
	QDESIGN_MUSIC = 1104,
	/// <summary></summary>
	VME_VMPCM = 1664,
	/// <summary></summary>
	TPC = 1665,
	/// <summary></summary>
	OLIGSM = 4096,
	/// <summary></summary>
	OLIADPCM = 4097,
	/// <summary></summary>
	OLICELP = 4098,
	/// <summary></summary>
	OLISBC = 4099,
	/// <summary></summary>
	OLIOPR = 4100,
	/// <summary></summary>
	LH_CODEC = 4352,
	/// <summary></summary>
	NORRIS = 5120,
	/// <summary></summary>
	SOUNDSPACE_MUSICOMPRESS = 5376,
	/// <summary>
	/// Advanced Audio Coding (AAC) audio in Audio Data Transport Stream (ADTS) format.
	/// The format block is a WAVEFORMATEX structure with wFormatTag equal to WAVE_FORMAT_MPEG_ADTS_AAC.
	/// </summary>
	/// <remarks>
	/// The WAVEFORMATEX structure specifies the core AAC-LC sample rate and number of channels, 
	/// prior to applying spectral band replication (SBR) or parametric stereo (PS) tools, if present.
	/// No additional data is required after the WAVEFORMATEX structure.
	/// </remarks>
	MPEG_ADTS_AAC = 5632,
	/// <summary></summary>
	MPEG_RAW_AAC = 5633,
	/// <summary>
	/// MPEG-4 audio transport stream with a synchronization layer (LOAS) and a multiplex layer (LATM).
	/// The format block is a WAVEFORMATEX structure with wFormatTag equal to WAVE_FORMAT_MPEG_LOAS.
	/// </summary>
	/// <remarks>
	/// The WAVEFORMATEX structure specifies the core AAC-LC sample rate and number of channels, 
	/// prior to applying spectral SBR or PS tools, if present.
	/// No additional data is required after the WAVEFORMATEX structure.
	/// </remarks>
	MPEG_LOAS = 5634,
	/// <summary>NOKIA_MPEG_ADTS_AAC</summary>
	NOKIA_MPEG_ADTS_AAC = 5640,
	/// <summary>NOKIA_MPEG_RAW_AAC</summary>
	NOKIA_MPEG_RAW_AAC = 5641,
	/// <summary>VODAFONE_MPEG_ADTS_AAC</summary>
	VODAFONE_MPEG_ADTS_AAC = 5642,
	/// <summary>VODAFONE_MPEG_RAW_AAC</summary>
	VODAFONE_MPEG_RAW_AAC = 5643,
	/// <summary>
	/// High-Efficiency Advanced Audio Coding (HE-AAC) stream.
	/// The format block is an HEAACWAVEFORMAT structure.
	/// </summary>
	MPEG_HEAAC = 5648,
	/// <summary>
	/// WAVE_FORMAT_DVM
	/// </summary>
	DVM = 8192,
	/// <summary>
	/// WAVE_FORMAT_VORBIS1 "Og" Original stream compatible
	/// </summary>
	Vorbis1 = 26447,
	/// <summary>
	/// WAVE_FORMAT_VORBIS2 "Pg" Have independent header
	/// </summary>
	Vorbis2 = 26448,
	/// <summary>
	/// WAVE_FORMAT_VORBIS3 "Qg" Have no codebook header
	/// </summary>
	Vorbis3 = 26449,
	/// <summary>
	/// WAVE_FORMAT_VORBIS1P "og" Original stream compatible
	/// </summary>
	Vorbis1P = 26479,
	/// <summary>
	/// WAVE_FORMAT_VORBIS2P "pg" Have independent headere
	/// </summary>
	Vorbis2P = 26480,
	/// <summary>
	/// WAVE_FORMAT_VORBIS3P "qg" Have no codebook header
	/// </summary>
	Vorbis3P = 26481
}

using ManagedBass.Engine;

namespace ManagedBass.Fx
{
    public static class BassFx
    {
        public static Version Version { get; } = new Version(2, 4, 12, 6);

        // Tempo and direction are native abilities of every voice, so there is no need for streams wrapping other streams.
        public static int TempoCreate(int Channel, BassFlags Flags) => Channel;
        public static int ReverseCreate(int Channel, float DecodingBlockLength, BassFlags Flags) => Channel;
    }
}

namespace ManagedBass.Mix
{
    public static class BassMix
    {
        public static Version Version { get; } = new Version(2, 4, 12, 0);

        public static int CreateMixerStream(int Frequency, int Channels, BassFlags Flags)
        {
            Bass.Succeed();
            return Bass.Allocate(new Mixer());
        }

        public static bool MixerAddChannel(int Handle, int Channel, BassFlags Flags)
        {
            if (Bass.Get<Mixer>(Handle) is not { } mixer || Bass.Get<Voice>(Channel) is not { } voice || voice.Mixer != null)
                return false;

            voice.SetMixer(mixer);
            if ((Flags & BassFlags.MixerChanPause) == 0)
                voice.Play();
            return true;
        }

        public static bool MixerRemoveChannel(int Handle)
        {
            if (Bass.Get<Voice>(Handle) is not { } voice)
                return false;

            voice.Pause();
            voice.SetMixer(null);
            return true;
        }

        public static int[] MixerGetChannels(int Handle)
            => Bass.Get<Mixer>(Handle)?.Voices.Select(v => v.Handle).ToArray() ?? Array.Empty<int>();

        public static BassFlags ChannelFlags(int Handle, BassFlags Flags, BassFlags Mask)
        {
            if (Bass.Get<Voice>(Handle) is not { } voice)
                return unchecked((BassFlags)(-1));

            if ((Mask & BassFlags.MixerChanPause) != 0)
            {
                if ((Flags & BassFlags.MixerChanPause) != 0)
                    voice.Pause();
                else
                    voice.Play();
            }

            return (voice.Flags & ~BassFlags.MixerChanPause) | (voice.Paused ? BassFlags.MixerChanPause : 0);
        }

        public static bool ChannelHasFlag(int Handle, BassFlags Flag) => ChannelFlags(Handle, 0, 0).HasFlag(Flag);
        public static bool ChannelAddFlag(int Handle, BassFlags Flag) => ChannelFlags(Handle, Flag, Flag).HasFlag(Flag);
        public static bool ChannelRemoveFlag(int Handle, BassFlags Flag) => !ChannelFlags(Handle, 0, Flag).HasFlag(Flag);

        public static long ChannelGetPosition(int Handle, PositionFlags Mode = PositionFlags.Bytes) => Bass.ChannelGetPosition(Handle, Mode);
        public static bool ChannelSetPosition(int Handle, long Position, PositionFlags Mode = PositionFlags.Bytes) => Bass.ChannelSetPosition(Handle, Position, Mode);

        public static int ChannelGetLevel(int Handle, float[] Levels, float Length, LevelRetrievalFlags Flags)
            => Bass.ChannelGetLevel(Handle, Levels, Length, Flags) ? 1 : -1;

        public static int ChannelGetData(int Handle, float[] Buffer, int Length) => Bass.ChannelGetData(Handle, Buffer, Length);

        public static int ChannelSetSync(int Handle, SyncFlags Type, long Parameter, SyncProcedure Procedure, IntPtr User = default)
            => Bass.ChannelSetSync(Handle, Type, Parameter, Procedure, User);

        public static bool ChannelRemoveSync(int Handle, int Sync) => Bass.ChannelRemoveSync(Handle, Sync);
    }
}

namespace ManagedBass.Wasapi
{
    /// <summary>Windows only, and never reached on this platform. Exists so that upstream compiles unmodified.</summary>
    public static class BassWasapi
    {
        public static bool Init(int Device, int Frequency = 0, int Channels = 0, WasapiInitFlags Flags = WasapiInitFlags.Shared, float Buffer = 0,
                                float Period = 0, WasapiProcedure Procedure = null, IntPtr User = default) => false;

        public static bool GetDeviceInfo(int Device, out WasapiDeviceInfo Info)
        {
            Info = default;
            return false;
        }

        public static bool GetInfo(out WasapiInfo Info)
        {
            Info = new WasapiInfo();
            return false;
        }

        public static bool SetNotify(WasapiNotifyProcedure Procedure, IntPtr User = default) => false;
        public static bool Start() => false;
        public static bool Stop(bool Reset = true) => false;
        public static bool Free() => false;
    }
}

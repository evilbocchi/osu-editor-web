using ManagedBass.Engine;

namespace ManagedBass;

/// <summary>
/// The subset of BASS which osu! relies on, implemented on top of the Web Audio API.
/// If an upstream update starts using something new, it will surface as a compile error naming what to add here.
/// </summary>
public static unsafe class Bass
{
    public const int NoSoundDevice = 0;
    public const int DefaultDevice = -1;

    private static readonly Dictionary<int, object> handles = new();
    private static readonly Dictionary<int, int> fxMixers = new();
    private static readonly HashSet<int> initialisedDevices = new();
    private static int lastHandle;

    public static Errors LastError { get; private set; }
    public static Version Version { get; } = new Version(2, 4, 17, 0);
    public static double CPUUsage => 0;

    internal static int Allocate(object value)
    {
        handles[++lastHandle] = value;
        return lastHandle;
    }

    internal static int HandleOf(Mixer mixer)
    {
        foreach (var pair in handles)
        {
            if (pair.Value == mixer)
                return pair.Key;
        }

        return 0;
    }

    internal static T? Get<T>(int handle) where T : class
    {
        if (handles.TryGetValue(handle, out object? value) && value is T typed)
        {
            LastError = Errors.OK;
            return typed;
        }

        LastError = Errors.Handle;
        return null;
    }

    private static bool fail(Errors error)
    {
        LastError = error;
        return false;
    }

    internal static bool Succeed()
    {
        LastError = Errors.OK;
        return true;
    }

    /// <summary>
    /// Processes what the audio thread reported since the last call. Has no equivalent in BASS (which has its own threads);
    /// the web game host calls this once per frame.
    /// </summary>
    public static void Pump()
    {
        if (Worklet.EventCount() > 0)
        {
            double[] events = Worklet.TakeEvents();

            for (int i = 0; i + 5 < events.Length; i += 6)
            {
                if (handles.TryGetValue((int)events[i], out object? value) && value is Voice voice)
                    voice.OnEvent((int)events[i + 1], events[i + 2], events[i + 3], events[i + 4], (int)events[i + 5]);
            }
        }

        foreach (object value in handles.Values.ToArray())
            (value as Voice)?.Update();
    }

    #region Devices and configuration

    private static int currentDevice = -1;

    public static int DeviceCount => 2;

    public static int CurrentDevice
    {
        get => currentDevice;
        set => currentDevice = value;
    }

    public static bool GetDeviceInfo(int device, out DeviceInfo info)
    {
        info = default;
        if (device is < 0 or > 1)
            return fail(Errors.Device);

        info = new DeviceInfo
        {
            Name = device == 0 ? "No sound" : "Default",
            Driver = device == 0 ? "" : "web",
            IsDefault = device == 1,
            IsEnabled = true,
            IsInitialized = initialisedDevices.Contains(device),
        };
        return Succeed();
    }

    public static DeviceInfo GetDeviceInfo(int device)
    {
        GetDeviceInfo(device, out var info);
        return info;
    }

    public static bool Init(int Device = -1, int Frequency = 44100, DeviceInitFlags Flags = DeviceInitFlags.Default, IntPtr Win = default, IntPtr ClsID = default)
    {
        if (Device == -1)
            Device = 1;
        if (Device is < 0 or > 1)
            return fail(Errors.Device);

        initialisedDevices.Add(Device);
        currentDevice = Device;
        return Succeed();
    }

    public static bool Free()
    {
        initialisedDevices.Remove(currentDevice);
        return Succeed();
    }

    public static int UpdatePeriod { get; set; }
    public static int DeviceBufferLength { get; set; }
    public static int PlaybackBufferLength { get; set; }
    public static bool DeviceNonStop { get; set; }

    public static bool Configure(Configuration option, bool value) => Succeed();
    public static bool Configure(Configuration option, int value) => Succeed();
    public static bool Configure(Configuration option, IntPtr value) => Succeed();

    #endregion

    #region Streams

    public static int CreateStream(StreamSystem System, BassFlags Flags, FileProcedures Procedures, IntPtr User = default)
    {
        long length = Procedures.Length(User);

        if (length is <= 0 or > int.MaxValue)
        {
            LastError = Errors.FileOpen;
            return 0;
        }

        byte[] data = new byte[length];
        int total = 0;

        Procedures.Seek(0, User);

        fixed (byte* pointer = data)
        {
            while (total < length)
            {
                int read = Procedures.Read((IntPtr)(pointer + total), (int)length - total, User);
                if (read <= 0)
                    break;

                total += read;
            }
        }

        return createStream(data.AsSpan(0, total), Flags);
    }

    public static int CreateStream(byte[] Memory, long Offset, long Length, BassFlags Flags)
        => createStream(Memory.AsSpan((int)Offset, (int)Length), Flags);

    private static int createStream(ReadOnlySpan<byte> data, BassFlags flags)
    {
        var sound = Sound.Open(data);

        if (sound == null)
        {
            LastError = Errors.FileFormat;
            return 0;
        }

        return createVoice(sound, flags, null);
    }

    private static int createVoice(Sound sound, BassFlags flags, SampleHandle? sample)
    {
        LastError = Errors.OK;
        int handle = ++lastHandle;
        handles[handle] = new Voice(handle, sound, sample) { Flags = flags };
        return handle;
    }

    public static bool StreamFree(int Handle)
    {
        if (!handles.Remove(Handle, out object? value))
            return fail(Errors.Handle);

        switch (value)
        {
            case Voice voice:
                voice.Free();
                break;

            case Mixer mixer:
                foreach (var voice in mixer.Voices.ToArray())
                    voice.SetMixer(null);
                foreach (int filter in mixer.Filters)
                    Worklet.Send(Command.RemoveFilter, Handle, filter);
                break;
        }

        return Succeed();
    }

    #endregion

    #region Samples

    public static int SampleLoad(byte[] Memory, long Offset, int Length, int MaxNoOfPlaybacks, BassFlags Flags)
        => sampleLoad(Memory.AsSpan((int)Offset, Length), MaxNoOfPlaybacks);

    public static int SampleLoad(IntPtr Memory, long Offset, int Length, int MaxNoOfPlaybacks, BassFlags Flags)
        => sampleLoad(new ReadOnlySpan<byte>((byte*)Memory + Offset, Length), MaxNoOfPlaybacks);

    private static int sampleLoad(ReadOnlySpan<byte> data, int max)
    {
        var sound = Sound.Open(data);

        // Skins commonly silence sounds with an empty file, which BASS also rejects.
        if (sound == null || sound.Frames == 0)
        {
            sound?.Release();
            LastError = Errors.FileFormat;
            return 0;
        }

        LastError = Errors.OK;
        return Allocate(new SampleHandle(sound, max));
    }

    public static bool SampleFree(int Handle)
    {
        if (Get<SampleHandle>(Handle) is not { } sample)
            return false;

        handles.Remove(Handle);
        sample.Sound.Release();
        return Succeed();
    }

    public static int SampleGetChannel(int Sample, BassFlags Flags)
    {
        if (Get<SampleHandle>(Sample) is not { } sample)
            return 0;

        sample.Sound.AddReference();
        return createVoice(sample.Sound, Flags, sample);
    }

    public static bool SampleGetInfo(int Handle, SampleInfo Info)
    {
        if (Get<SampleHandle>(Handle) is not { } sample)
            return false;

        Info.Frequency = sample.Sound.Frequency;
        Info.Channels = sample.Sound.Channels;
        Info.Length = sample.Sound.Frames * sample.Sound.Channels * sizeof(short);
        Info.OriginalResolution = sample.Sound.Bits;
        Info.Max = sample.Max;
        return true;
    }

    public static SampleInfo SampleGetInfo(int Handle)
    {
        var info = new SampleInfo();
        SampleGetInfo(Handle, info);
        return info;
    }

    public static bool SampleSetInfo(int Handle, SampleInfo Info)
    {
        if (Get<SampleHandle>(Handle) is not { } sample)
            return false;

        sample.Max = Info.Max;
        return true;
    }

    #endregion

    #region Channels

    public static bool ChannelGetInfo(int Handle, out ChannelInfo Info)
    {
        Info = default;
        if (Get<Voice>(Handle) is not { } voice)
            return false;

        Info = new ChannelInfo(voice.Sound.Frequency, voice.Sound.Channels, voice.Flags, voice.Sound.Type, voice.Sound.Bits);
        return true;
    }

    public static ChannelInfo ChannelGetInfo(int Handle)
    {
        ChannelGetInfo(Handle, out var info);
        return info;
    }

    public static bool ChannelPlay(int Handle, bool Restart = false)
    {
        if (handles.TryGetValue(Handle, out object? value) && value is Mixer)
            return Succeed();

        if (Get<Voice>(Handle) is not { } voice)
            return false;

        if (Restart)
            voice.Seek(0);
        voice.Play();
        return true;
    }

    public static bool ChannelPause(int Handle)
    {
        if (Get<Voice>(Handle) is not { } voice)
            return false;

        voice.Pause();
        return true;
    }

    public static bool ChannelStop(int Handle) => ChannelPause(Handle);

    public static PlaybackState ChannelIsActive(int Handle)
    {
        if (!handles.TryGetValue(Handle, out object? value))
            return PlaybackState.Stopped;

        return value switch
        {
            Mixer => PlaybackState.Playing,
            Voice { Ended: true } => PlaybackState.Stopped,
            // A decoding channel inside a mixer is always "playing"; pausing is a property of the mixer.
            Voice { Mixer: not null } => PlaybackState.Playing,
            Voice voice when (voice.Flags & BassFlags.Decode) != 0 => voice.DecodeCursor < voice.Sound.Frames ? PlaybackState.Playing : PlaybackState.Stopped,
            Voice voice => voice.Paused ? PlaybackState.Paused : PlaybackState.Playing,
            _ => PlaybackState.Stopped,
        };
    }

    public static BassFlags ChannelFlags(int Handle, BassFlags Flags, BassFlags Mask)
    {
        if (Get<Voice>(Handle) is not { } voice)
            return unchecked((BassFlags)(-1));

        if ((Mask & BassFlags.Loop) != 0)
            voice.SetLoop((Flags & BassFlags.Loop) != 0);
        return voice.Flags;
    }

    public static bool ChannelHasFlag(int handle, BassFlags flag) => ChannelFlags(handle, 0, 0).HasFlag(flag);
    public static bool ChannelAddFlag(int handle, BassFlags flag) => ChannelFlags(handle, flag, flag).HasFlag(flag);
    public static bool ChannelRemoveFlag(int handle, BassFlags flag) => !ChannelFlags(handle, 0, flag).HasFlag(flag);

    public static bool ChannelSetDevice(int Handle, int Device) => Succeed();

    public static long ChannelGetLength(int Handle, PositionFlags Mode = PositionFlags.Bytes)
    {
        if (handles.TryGetValue(Handle, out object? value) && value is SampleHandle sample)
        {
            LastError = Errors.OK;
            return (long)sample.Sound.Frames * sample.Sound.Channels * sizeof(short);
        }

        return Get<Voice>(Handle) is { } voice ? (long)voice.Sound.Frames * voice.BytesPerFrame : -1;
    }

    public static double ChannelBytes2Seconds(int Handle, long Position)
    {
        if (handles.TryGetValue(Handle, out object? value) && value is SampleHandle sample)
            return (double)Position / (sample.Sound.Channels * sizeof(short)) / sample.Sound.Frequency;

        return Get<Voice>(Handle) is { } voice ? (double)Position / voice.BytesPerFrame / voice.Sound.Frequency : -1;
    }

    public static long ChannelSeconds2Bytes(int Handle, double Position)
        => Get<Voice>(Handle) is { } voice ? (long)(Position * voice.Sound.Frequency) * voice.BytesPerFrame : -1;

    public static long ChannelGetPosition(int Handle, PositionFlags Mode = PositionFlags.Bytes)
    {
        if (Get<Voice>(Handle) is not { } voice)
            return -1;

        double frame = voice.Mixer == null && (voice.Flags & BassFlags.Decode) != 0 ? voice.DecodeCursor : voice.Position;
        return (long)frame * voice.BytesPerFrame;
    }

    public static bool ChannelSetPosition(int Handle, long Position, PositionFlags Mode = PositionFlags.Bytes)
    {
        // Seeking a mixer to zero is how osu! asks for buffered audio to be dropped. Nothing is buffered here.
        if (handles.TryGetValue(Handle, out object? value) && value is Mixer)
            return Succeed();

        if (Get<Voice>(Handle) is not { } voice)
            return false;

        long frame = Position / voice.BytesPerFrame;
        if (frame < 0 || frame > voice.Sound.Frames)
            return fail(Errors.Position);

        if (voice.Mixer == null && (voice.Flags & BassFlags.Decode) != 0)
            voice.DecodeCursor = (int)frame;
        else
            voice.Seek(frame);
        return true;
    }

    public static bool ChannelSetAttribute(int Handle, ChannelAttribute Attribute, double Value) => ChannelSetAttribute(Handle, Attribute, (float)Value);

    public static bool ChannelSetAttribute(int Handle, ChannelAttribute Attribute, float Value)
    {
        if (handles.TryGetValue(Handle, out object? value) && value is Mixer)
        {
            if (Attribute == ChannelAttribute.Volume)
                Worklet.Send(Command.SetMixerGain, Handle, Value);
            return Succeed();
        }

        if (Get<Voice>(Handle) is not { } voice)
            return false;

        switch (Attribute)
        {
            case ChannelAttribute.Volume:
                voice.SetGain(Value, voice.Pan);
                break;

            case ChannelAttribute.Pan:
                voice.SetGain(voice.Volume, Value);
                break;

            case ChannelAttribute.Frequency:
                voice.SetFrequency(Value == 0 ? voice.Sound.Frequency : Value);
                break;

            case ChannelAttribute.Tempo:
                voice.SetTempo(1 + Value / 100);
                break;

            case ChannelAttribute.ReverseDirection:
                voice.SetDirection(Value < 0 ? -1 : 1);
                break;
        }

        return true;
    }

    public static bool ChannelGetAttribute(int Handle, ChannelAttribute Attribute, out float Value)
    {
        Value = 0;
        if (Get<Voice>(Handle) is not { } voice)
            return false;

        switch (Attribute)
        {
            case ChannelAttribute.Volume:
                Value = (float)voice.Volume;
                return true;

            case ChannelAttribute.Pan:
                Value = (float)voice.Pan;
                return true;

            case ChannelAttribute.Frequency:
                Value = (float)voice.Frequency;
                return true;

            case ChannelAttribute.Tempo:
                Value = (float)((voice.Tempo - 1) * 100);
                return true;

            case ChannelAttribute.Bitrate:
                Value = voice.Sound.Seconds > 0 ? (float)(voice.Sound.EncodedLength * 8 / voice.Sound.Seconds / 1000) : 0;
                return true;

            default:
                return fail(Errors.NotAvailable);
        }
    }

    public static double ChannelGetAttribute(int Handle, ChannelAttribute Attribute)
    {
        ChannelGetAttribute(Handle, Attribute, out float value);
        return value;
    }

    public static bool ChannelGetLevel(int Handle, float[] Levels, float Length, LevelRetrievalFlags Flags)
    {
        Array.Clear(Levels);
        if (handles.TryGetValue(Handle, out object? value) && value is Mixer)
            return Succeed();

        if (Get<Voice>(Handle) is not { } voice)
            return false;

        float left, right;
        Native.bassweb_level(voice.Sound.Samples, voice.Sound.Channels, voice.Sound.Frames, (int)voice.Position, (int)(Length * voice.Sound.Frequency), &left, &right);

        Levels[0] = left;
        if (Levels.Length > 1)
            Levels[1] = right;
        return true;
    }

    public static int ChannelGetData(int Handle, float[] Buffer, int Length)
    {
        fixed (float* buffer = Buffer)
            return getData(Handle, buffer, Length, Buffer.Length * sizeof(float));
    }

    public static int ChannelGetData(int Handle, IntPtr Buffer, int Length) => getData(Handle, (float*)Buffer, Length, int.MaxValue);

    private static int getData(int handle, float* buffer, int length, int capacity)
    {
        if (Get<Voice>(handle) is not { } voice)
            return -1;

        var sound = voice.Sound;
        bool decoding = voice.Mixer == null && (voice.Flags & BassFlags.Decode) != 0;
        int start = decoding ? voice.DecodeCursor : (int)voice.Position;

        if (decoding && start >= sound.Frames)
        {
            LastError = Errors.Ended;
            return -1;
        }

        // The sign bit marks a request for an FFT, whose size is encoded in the low bits of the high nibble (256 << n).
        if ((length & unchecked((int)0x80000000)) != 0)
        {
            int size = 256 << (length & 0xF);
            if (size / 2 * sizeof(float) > capacity)
                size = capacity / sizeof(float) * 2;

            Native.bassweb_fft(sound.Samples, sound.Channels, sound.Frames, start, size, buffer);

            int consumed = Math.Min(size, sound.Frames - start);
            if (decoding)
                voice.DecodeCursor += consumed;
            return consumed * voice.BytesPerFrame;
        }

        int frames = Math.Min((length & 0x0FFFFFFF) / voice.BytesPerFrame, sound.Frames - start);
        int count = frames * sound.Channels;
        short* source = (short*)sound.Samples + (long)start * sound.Channels;

        if ((voice.Flags & BassFlags.Float) != 0)
        {
            for (int i = 0; i < count; i++)
                buffer[i] = source[i] / 32768f;
        }
        else
            System.Buffer.MemoryCopy(source, buffer, count * sizeof(short), count * sizeof(short));

        if (decoding)
            voice.DecodeCursor += frames;
        return frames * voice.BytesPerFrame;
    }

    public static int ChannelSetSync(int Handle, SyncFlags Type, long Parameter, SyncProcedure Procedure, IntPtr User = default)
    {
        if (Get<Voice>(Handle) is not { } voice)
            return 0;

        int handle = ++lastHandle;
        voice.Syncs.Add(new Sync { Handle = handle, Type = Type, Procedure = Procedure, User = User });
        return handle;
    }

    public static bool ChannelRemoveSync(int Handle, int Sync)
        => Get<Voice>(Handle) is { } voice && voice.Syncs.RemoveAll(s => s.Handle == Sync) > 0;

    #endregion

    #region Effects

    public static int ChannelSetFX(int Handle, EffectType Type, int Priority)
    {
        if (Get<Mixer>(Handle) is not { } mixer)
            return 0;

        int handle = ++lastHandle;
        mixer.Filters.Add(handle);
        fxMixers[handle] = Handle;
        return handle;
    }

    public static bool ChannelRemoveFX(int Handle, int FX)
    {
        if (Get<Mixer>(Handle) is not { } mixer || !mixer.Filters.Remove(FX))
            return false;

        fxMixers.Remove(FX);
        Worklet.Send(Command.RemoveFilter, Handle, FX);
        return true;
    }

    public static bool FXSetParameters(int Handle, IEffectParameter Parameters)
    {
        if (!fxMixers.TryGetValue(Handle, out int mixer))
            return fail(Errors.Handle);

        // The remaining effects are only used by novelty mods, and pass audio through unchanged.
        if (Parameters is Fx.BQFParameters filter)
        {
            var (b0, b1, b2, a1, a2) = Biquad.Design(filter, 44100);
            Worklet.Send(Command.SetFilter, mixer, Handle, b0, b1, b2, a1, a2);
        }

        return Succeed();
    }

    #endregion
}

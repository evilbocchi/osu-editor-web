using System.Runtime.InteropServices.JavaScript;

namespace ManagedBass.Engine;

[StructLayout(LayoutKind.Sequential)]
internal struct NativeSound
{
    public IntPtr Samples;
    public int Frames;
    public int Channels;
    public int Frequency;
    public ChannelType Type;
    public int Bits;
}

internal static unsafe partial class Native
{
    private const string library = "bassweb";

    [DllImport(library)]
    public static extern int bassweb_decode(byte* data, int length, NativeSound* sound);

    [DllImport(library)]
    public static extern void bassweb_hash(byte* data, int length, UInt128* hash);

    [DllImport(library)]
    public static extern void bassweb_free(IntPtr samples);

    [DllImport(library)]
    public static extern void bassweb_level(IntPtr samples, int channels, int frames, int start, int count, float* left, float* right);

    [DllImport(library)]
    public static extern void bassweb_fft(IntPtr samples, int channels, int frames, int start, int size, float* output);
}

/// <summary>
/// Commands understood by the audio worklet. Keep in sync with audio-worklet.js.
/// </summary>
internal enum Command
{
    CreateVoice = 1, // voice, sound, frequency
    Play = 2, // voice, epoch
    Pause = 3, // voice, epoch, position
    Seek = 4, // voice, epoch, position
    SetRate = 5, // voice, frequency, tempo
    SetGain = 6, // voice, volume, pan
    SetLoop = 7, // voice, enabled
    FreeVoice = 8, // voice
    SetMixer = 9, // voice, mixer
    SetMixerGain = 10, // mixer, volume
    SetFilter = 11, // mixer, filter, b0, b1, b2, a1, a2
    RemoveFilter = 12, // mixer, filter
    FreeSound = 13, // sound
}

internal static partial class Worklet
{
    private const string module = "osu-web";

    /// <summary>Copies decoded samples out of the wasm heap and hands them to the audio thread.</summary>
    [JSImport("audio.createSound", module)]
    public static partial void CreateSound(int id, int channels, int frames, int pointer);

    [JSImport("audio.send", module)]
    public static partial void Send(int command, double a, double b, double c, double d, double e, double f, double g);

    /// <summary>The audio context time currently leaving the speakers, in seconds.</summary>
    [JSImport("audio.heardTime", module)]
    public static partial double HeardTime();

    [JSImport("audio.eventCount", module)]
    public static partial int EventCount();

    /// <summary>Drains events as a flat list of (voice, epoch, time, position, speed, flags).</summary>
    [JSImport("audio.takeEvents", module)]
    public static partial double[] TakeEvents();

    public static void Send(Command command, double a, double b = 0, double c = 0, double d = 0, double e = 0, double f = 0, double g = 0)
        => Send((int)command, a, b, c, d, e, f, g);
}

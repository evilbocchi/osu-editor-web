using System.Security.Cryptography;

namespace ManagedBass.Engine;

/// <summary>
/// Decoded audio, shared between everything which opened the same file (the editor opens a song several times over:
/// once to play it, again to draw its waveform, and again in each of the verify checks).
/// </summary>
internal sealed unsafe class Sound
{
    private static readonly Dictionary<UInt128, Sound> cache = new();

    // Recently released sounds are kept for a moment, as osu! regularly disposes and immediately reopens the same track.
    private static readonly LinkedList<Sound> released = new();
    private const long released_capacity = 64 << 20;

    private static int lastId;

    public IntPtr Samples => native.Samples;
    public int Frames => native.Frames;
    public int Channels => native.Channels;
    public int Frequency => native.Frequency;
    public ChannelType Type => native.Type;
    public int Bits => native.Bits;

    /// <summary>Size of the encoded file, used to derive a bitrate.</summary>
    public int EncodedLength { get; private init; }

    public double Seconds => Frequency > 0 ? (double)Frames / Frequency : 0;
    private long bytes => (long)Frames * Channels * sizeof(short);

    private readonly UInt128 key;
    private NativeSound native;
    private int references;
    private int workletId;

    private Sound(UInt128 key) => this.key = key;

    public static Sound? Open(ReadOnlySpan<byte> data)
    {
        Span<byte> hash = stackalloc byte[16];
        MD5.HashData(data, hash);
        var key = MemoryMarshal.Read<UInt128>(hash);

        if (cache.TryGetValue(key, out var existing))
        {
            if (existing.references++ == 0)
                released.Remove(existing);
            return existing;
        }

        var sound = new Sound(key) { EncodedLength = data.Length, references = 1 };

        fixed (byte* pointer = data)
        fixed (NativeSound* output = &sound.native)
        {
            if (Native.bassweb_decode(pointer, data.Length, output) == 0)
                return null;
        }

        cache[key] = sound;
        return sound;
    }

    /// <summary>
    /// The id by which the audio thread knows this sound, uploading it on first use.
    /// Sounds which are only analysed (ie. waveforms) are never uploaded.
    /// </summary>
    public int WorkletId
    {
        get
        {
            if (workletId == 0)
            {
                workletId = ++lastId;
                Worklet.CreateSound(workletId, Channels, Frames, (int)Samples);
            }

            return workletId;
        }
    }

    public void AddReference() => references++;

    public void Release()
    {
        if (--references > 0)
            return;

        released.AddLast(this);

        long total = released.Sum(s => s.bytes);

        while (total > released_capacity && released.First is { } oldest)
        {
            total -= oldest.Value.bytes;
            released.RemoveFirst();
            oldest.Value.free();
        }
    }

    private void free()
    {
        cache.Remove(key);
        if (workletId != 0)
            Worklet.Send(Command.FreeSound, workletId);
        Native.bassweb_free(native.Samples);
        native = default;
    }
}

namespace ManagedBass.Engine;

internal sealed class Sync
{
    public required int Handle;
    public required SyncFlags Type;
    public required SyncProcedure Procedure;
    public required IntPtr User;
}

internal sealed class Mixer
{
    public readonly List<Voice> Voices = new();
    public readonly HashSet<int> Filters = new();
}

/// <summary>
/// Something playable (or merely decodable), corresponding to a BASS stream or sample channel.
/// </summary>
/// <remarks>
/// The audio thread owns the true playback state. It reports every discontinuity as "at context time T, playback was at position P
/// moving at speed S", from which this class can answer exactly which part of the sound is audible at any moment, without
/// a round trip and regardless of how irregularly the game is running.
/// </remarks>
internal sealed class Voice
{
    private readonly record struct Segment(double Time, double Position, double Speed);

    public readonly int Handle;
    public readonly Sound Sound;
    public readonly SampleHandle? Sample;
    public readonly List<Sync> Syncs = new();

    public BassFlags Flags;
    public Mixer? Mixer;

    /// <summary>Read cursor, in frames, for streams which are being decoded directly.</summary>
    public int DecodeCursor;

    public double Frequency { get; private set; }
    public double Tempo { get; private set; } = 1;
    public double Volume { get; private set; } = 1;
    public double Pan { get; private set; }

    public bool Paused { get; private set; } = true;
    public bool Ended { get; private set; }

    private int direction = 1;
    private int epoch;
    private bool acknowledged = true;
    private bool created;

    // The position reported until the audio thread has caught up with the latest play, pause or seek.
    private double restingPosition;
    private double endsAt = double.PositiveInfinity;

    private readonly List<Segment> segments = new();
    private readonly Queue<double> loopsAt = new();

    public Voice(int handle, Sound sound, SampleHandle? sample)
    {
        Handle = handle;
        Sound = sound;
        Sample = sample;
        Frequency = sound.Frequency;
    }

    public int BytesPerFrame => Sound.Channels * ((Flags & BassFlags.Float) != 0 ? 4 : (Flags & BassFlags.Byte) != 0 ? 1 : 2);

    private void ensureCreated()
    {
        if (created)
            return;

        created = true;
        Worklet.Send(Command.CreateVoice, Handle, Sound.WorkletId, Frequency * direction);
        Worklet.Send(Command.SetRate, Handle, Frequency * direction, Tempo);
        Worklet.Send(Command.SetGain, Handle, Volume, Pan);
        Worklet.Send(Command.SetLoop, Handle, (Flags & BassFlags.Loop) != 0 ? 1 : 0);
        if (Mixer != null)
            Worklet.Send(Command.SetMixer, Handle, Bass.HandleOf(Mixer));
    }

    /// <summary>The position currently audible, in frames.</summary>
    public double Position
    {
        get
        {
            if (!acknowledged || segments.Count == 0)
                return restingPosition;

            double now = Worklet.HeardTime();

            while (segments.Count > 1 && segments[1].Time <= now)
                segments.RemoveAt(0);

            var segment = segments[0];
            double position = segment.Position + Math.Max(0, now - segment.Time) * segment.Speed;
            return Math.Clamp(position, 0, Sound.Frames);
        }
    }

    public void Play()
    {
        if (!Paused || Ended)
            return;

        ensureCreated();
        restingPosition = Position;
        Paused = false;
        beginEpoch();
        Worklet.Send(Command.Play, Handle, epoch);
        Sample?.NotifyPlaying(this);
    }

    public void Pause()
    {
        if (Paused)
            return;

        // Rewind to what was actually heard, so that resuming neither skips ahead nor makes the reported time jump.
        restingPosition = Position;
        Paused = true;
        beginEpoch();
        Worklet.Send(Command.Pause, Handle, epoch, restingPosition);
    }

    public void Seek(double position)
    {
        ensureCreated();
        restingPosition = Math.Clamp(position, 0, Sound.Frames);
        Ended = false;
        beginEpoch();
        Worklet.Send(Command.Seek, Handle, epoch, restingPosition);
    }

    /// <summary>Permanently silence this voice, as BASS does when a sample exceeds its playback limit.</summary>
    public void Kill()
    {
        Pause();
        Ended = true;
    }

    private void beginEpoch()
    {
        epoch++;
        acknowledged = false;
        endsAt = double.PositiveInfinity;
        segments.Clear();
        loopsAt.Clear();
    }

    public void SetFrequency(double frequency)
    {
        if (Frequency == frequency) return;

        Frequency = frequency;
        sendRate();
    }

    public void SetTempo(double tempo)
    {
        if (Tempo == tempo) return;

        Tempo = tempo;
        sendRate();
    }

    public void SetDirection(int value)
    {
        if (direction == value) return;

        direction = value;
        sendRate();
    }

    private void sendRate()
    {
        if (created)
            Worklet.Send(Command.SetRate, Handle, Frequency * direction, Tempo);
    }

    public void SetGain(double volume, double pan)
    {
        if (Volume == volume && Pan == pan) return;

        Volume = volume;
        Pan = pan;
        if (created)
            Worklet.Send(Command.SetGain, Handle, Volume, Pan);
    }

    public void SetLoop(bool loop)
    {
        if (((Flags & BassFlags.Loop) != 0) == loop) return;

        Flags = loop ? Flags | BassFlags.Loop : Flags & ~BassFlags.Loop;
        if (created)
            Worklet.Send(Command.SetLoop, Handle, loop ? 1 : 0);
    }

    public void SetMixer(Mixer? mixer)
    {
        Mixer?.Voices.Remove(this);
        Mixer = mixer;
        mixer?.Voices.Add(this);
        if (created)
            Worklet.Send(Command.SetMixer, Handle, mixer == null ? 0 : Bass.HandleOf(mixer));
    }

    public void OnEvent(int eventEpoch, double time, double position, double speed, int flags)
    {
        if (eventEpoch != epoch)
            return;

        acknowledged = true;
        segments.Add(new Segment(time, position, speed));

        if ((flags & 1) != 0)
            endsAt = time;
        if ((flags & 2) != 0)
            loopsAt.Enqueue(time);
    }

    /// <summary>Raise syncs which have become audible.</summary>
    public void Update()
    {
        if (loopsAt.Count > 0 && loopsAt.Peek() <= Worklet.HeardTime())
        {
            loopsAt.Dequeue();
            raise(SyncFlags.End);
        }

        if (!Ended && !double.IsPositiveInfinity(endsAt) && endsAt <= Worklet.HeardTime())
        {
            endsAt = double.PositiveInfinity;
            Ended = true;
            Paused = true;
            restingPosition = direction < 0 ? 0 : Sound.Frames;
            segments.Clear();
            raise(SyncFlags.End);
        }
    }

    private void raise(SyncFlags type)
    {
        foreach (var sync in Syncs.ToArray())
        {
            if ((sync.Type & ~(SyncFlags.Onetime | SyncFlags.Mixtime)) == type)
                sync.Procedure(sync.Handle, Handle, 0, sync.User);
        }
    }

    public void Free()
    {
        SetMixer(null);
        Syncs.Clear();
        Sample?.NotifyFreed(this);
        if (created)
            Worklet.Send(Command.FreeVoice, Handle);
        Sound.Release();
    }
}

internal sealed class SampleHandle
{
    public readonly Sound Sound;
    public int Max;

    private readonly List<Voice> playing = new();

    public SampleHandle(Sound sound, int max)
    {
        Sound = sound;
        Max = max;
    }

    public void NotifyPlaying(Voice voice)
    {
        playing.RemoveAll(v => v.Paused || v == voice);
        while (playing.Count >= Math.Max(1, Max))
        {
            playing[0].Kill();
            playing.RemoveAt(0);
        }

        playing.Add(voice);
    }

    public void NotifyFreed(Voice voice) => playing.Remove(voice);
}

// Audio decoding and analysis for the ManagedBass shim (see shims/ManagedBass).
// Decoding happens here rather than through the browser so that sample offsets match desktop osu! exactly:
// browsers disagree with each other (and with BASS) on how much encoder delay to trim from MP3s.
#include <math.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

#define DR_MP3_IMPLEMENTATION
#define DR_MP3_NO_STDIO
#include "third_party/dr_mp3.h"
#define DR_WAV_IMPLEMENTATION
#define DR_WAV_NO_STDIO
#include "third_party/dr_wav.h"
#define DR_FLAC_IMPLEMENTATION
#define DR_FLAC_NO_STDIO
#include "third_party/dr_flac.h"
#define STB_VORBIS_NO_STDIO
#define STB_VORBIS_NO_PUSHDATA_API
#include "third_party/stb_vorbis.c"

// Matches the values of ManagedBass.ChannelType.
enum { TYPE_OGG = 0x10002, TYPE_MP3 = 0x10005, TYPE_FLAC = 0x10900, TYPE_WAVE_PCM = 0x50001, TYPE_WAVE_FLOAT = 0x50003, TYPE_WAVE = 0x40000 };

typedef struct {
    int16_t* samples;
    int32_t frames;
    int32_t channels;
    int32_t frequency;
    int32_t type;
    int32_t bits;
} bassweb_sound;

static int is_mp3_frame(const uint8_t* p)
{
    return p[0] == 0xFF && (p[1] & 0xE0) == 0xE0 && (p[1] & 0x18) != 0x08 && (p[1] & 0x06) != 0 && (p[2] & 0xF0) != 0xF0 && (p[2] & 0x0C) != 0x0C;
}

static int decode_mp3(const uint8_t* data, size_t length, bassweb_sound* out)
{
    drmp3 mp3;
    if (!drmp3_init_memory(&mp3, data, length, NULL))
        return 0;

    // osu! runs BASS with BASS_CONFIG_MP3_OLDGAPS, which only trims what a LAME/Xing header asks for (dr_mp3 does the same).
    size_t capacity = (size_t)mp3.sampleRate * 60, frames = 0;
    const int channels = mp3.channels;
    int16_t* samples = malloc(capacity * channels * sizeof(int16_t));

    while (samples) {
        if (frames == capacity) {
            capacity += capacity / 2;
            int16_t* grown = realloc(samples, capacity * channels * sizeof(int16_t));
            if (!grown) {
                free(samples);
                samples = NULL;
                break;
            }
            samples = grown;
        }

        size_t read = (size_t)drmp3_read_pcm_frames_s16(&mp3, capacity - frames, samples + frames * channels);
        frames += read;
        if (read == 0)
            break;
    }

    out->channels = channels;
    out->frequency = mp3.sampleRate;
    out->type = TYPE_MP3;
    drmp3_uninit(&mp3);

    if (!samples || frames == 0) {
        free(samples);
        return 0;
    }

    int16_t* shrunk = realloc(samples, frames * channels * sizeof(int16_t));
    out->samples = shrunk ? shrunk : samples;
    out->frames = (int32_t)frames;
    return 1;
}

static int decode_wav(const uint8_t* data, size_t length, bassweb_sound* out)
{
    drwav wav;
    if (!drwav_init_memory(&wav, data, length, NULL))
        return 0;

    out->channels = wav.channels;
    out->frequency = wav.sampleRate;
    out->bits = wav.bitsPerSample;
    out->type = wav.translatedFormatTag == DR_WAVE_FORMAT_PCM ? TYPE_WAVE_PCM
        : wav.translatedFormatTag == DR_WAVE_FORMAT_IEEE_FLOAT ? TYPE_WAVE_FLOAT
        : (TYPE_WAVE | wav.translatedFormatTag);

    // Header frame counts of hitsounds in the wild are frequently wrong, so never trust them past the size of the file.
    drwav_uint64 frames = wav.totalPCMFrameCount;
    const drwav_uint64 most = (drwav_uint64)length * 8 + 1;
    if (frames > most)
        frames = most;

    out->samples = malloc((size_t)(frames ? frames : 1) * wav.channels * sizeof(int16_t));
    out->frames = out->samples ? (int32_t)drwav_read_pcm_frames_s16(&wav, frames, out->samples) : 0;
    drwav_uninit(&wav);
    return out->samples != NULL;
}

static int decode_flac(const uint8_t* data, size_t length, bassweb_sound* out)
{
    drflac* flac = drflac_open_memory(data, length, NULL);
    if (!flac)
        return 0;

    out->channels = flac->channels;
    out->frequency = flac->sampleRate;
    out->bits = flac->bitsPerSample;
    out->type = TYPE_FLAC;
    out->samples = malloc((size_t)flac->totalPCMFrameCount * flac->channels * sizeof(int16_t));
    out->frames = out->samples ? (int32_t)drflac_read_pcm_frames_s16(flac, flac->totalPCMFrameCount, out->samples) : 0;
    drflac_close(flac);
    return out->samples != NULL && out->frames > 0;
}

static int decode_ogg(const uint8_t* data, size_t length, bassweb_sound* out)
{
    short* samples = NULL;
    int channels = 0, frequency = 0;
    int frames = stb_vorbis_decode_memory(data, (int)length, &channels, &frequency, &samples);
    if (frames < 0)
        return 0;

    out->samples = samples;
    out->frames = frames;
    out->channels = channels;
    out->frequency = frequency;
    out->type = TYPE_OGG;
    return 1;
}

int bassweb_decode(const uint8_t* data, int32_t length, bassweb_sound* out)
{
    memset(out, 0, sizeof(*out));
    if (length < 12)
        return 0;

    int ok;
    if (!memcmp(data, "OggS", 4))
        ok = decode_ogg(data, length, out);
    else if (!memcmp(data, "RIFF", 4) || !memcmp(data, "RIFX", 4) || !memcmp(data, "RF64", 4) || !memcmp(data, "FORM", 4))
        ok = decode_wav(data, length, out);
    else if (!memcmp(data, "fLaC", 4))
        ok = decode_flac(data, length, out);
    else {
        // MP3 has no magic number. Accept an ID3 tag, or a frame header near the start (some files have leading junk).
        int plausible = !memcmp(data, "ID3", 3);
        for (int i = 0; !plausible && i < length - 4 && i < 65536; i++)
            plausible = is_mp3_frame(data + i);
        ok = plausible && decode_mp3(data, length, out);
    }

    if (!ok) {
        free(out->samples);
        memset(out, 0, sizeof(*out));
    }
    return ok;
}

void bassweb_free(int16_t* samples)
{
    free(samples);
}

// A 128-bit fingerprint to recognise files by. Speed is all that matters, as each of them comes from the user.
void bassweb_hash(const uint8_t* data, int32_t length, uint64_t* out)
{
    uint64_t a = 0x9E3779B97F4A7C15ull ^ (uint64_t)length, b = 0xC2B2AE3D27D4EB4Full;
    for (int32_t i = 0; i < length; i += 8) {
        uint64_t word = 0;
        memcpy(&word, data + i, length - i < 8 ? length - i : 8);
        a = (a ^ word) * 0xFF51AFD7ED558CCDull;
        a ^= a >> 32;
        b = (b + word) * 0xC4CEB9FE1A85EC53ull;
        b ^= b >> 29;
    }
    out[0] = a;
    out[1] = b;
}

// Peak level per channel over a window, as BASS_ChannelGetLevelEx.
void bassweb_level(const int16_t* samples, int32_t channels, int32_t frames, int32_t start, int32_t count, float* out_left, float* out_right)
{
    int left = 0, right = 0;
    const int second = channels > 1 ? 1 : 0;
    int end = start + count;
    if (start < 0) start = 0;
    if (end > frames) end = frames;

    for (int i = start; i < end; i++) {
        int l = abs(samples[i * channels]), r = abs(samples[i * channels + second]);
        if (l > left) left = l;
        if (r > right) right = r;
    }

    *out_left = left / 32768.0f;
    *out_right = right / 32768.0f;
}

#define MAX_FFT 8192

// Magnitudes of a Hann-windowed FFT of all channels mixed together, as BASS_ChannelGetData with BASS_DATA_FFTxxx.
// Writes size / 2 bins. Samples past the end of the sound are treated as silence.
void bassweb_fft(const int16_t* samples, int32_t channels, int32_t frames, int32_t start, int32_t size, float* out)
{
    static float re[MAX_FFT], im[MAX_FFT], window[MAX_FFT], cosines[MAX_FFT / 2], sines[MAX_FFT / 2];
    static int prepared;

    if (size > MAX_FFT)
        return;

    if (prepared != size) {
        for (int i = 0; i < size; i++)
            window[i] = 0.5f - 0.5f * cosf(2 * (float)M_PI * i / size);
        for (int i = 0; i < size / 2; i++) {
            cosines[i] = cosf(2 * (float)M_PI * i / size);
            sines[i] = -sinf(2 * (float)M_PI * i / size);
        }
        prepared = size;
    }

    int bits = 0;
    while ((1 << bits) < size)
        bits++;

    const float scale = 1.0f / (32768.0f * channels);

    for (int i = 0; i < size; i++) {
        float value = 0;
        int frame = start + i;
        if (frame >= 0 && frame < frames)
            for (int c = 0; c < channels; c++)
                value += samples[frame * channels + c];

        unsigned reversed = 0;
        for (int b = 0; b < bits; b++)
            reversed |= ((i >> b) & 1u) << (bits - 1 - b);
        re[reversed] = value * scale * window[i];
        im[reversed] = 0;
    }

    for (int half = 1; half < size; half *= 2) {
        const int step = size / (half * 2);
        for (int group = 0; group < size; group += half * 2) {
            for (int k = 0; k < half; k++) {
                const float wr = cosines[k * step], wi = sines[k * step];
                const int a = group + k, b = a + half;
                const float tr = re[b] * wr - im[b] * wi, ti = re[b] * wi + im[b] * wr;
                re[b] = re[a] - tr;
                im[b] = im[a] - ti;
                re[a] += tr;
                im[a] += ti;
            }
        }
    }

    for (int i = 0; i < size / 2; i++)
        out[i] = sqrtf(re[i] * re[i] + im[i] * im[i]) * 4.0f / size;
}

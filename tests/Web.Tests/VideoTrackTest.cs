using System.Buffers.Binary;
using NUnit.Framework;
using osu.Framework.Graphics.Video.Web;

namespace Web.Tests;

[TestFixture]
public class VideoTrackTest
{
    private static readonly string root = findRoot();

    // Numbers of frames and key frames are as reported by ffprobe.
    [TestCase("osu-framework/osu.Framework.Tests/Resources/Videos/h264.mp4", "avc1.64001e", 3903, 16, 65050)]
    [TestCase("osu-framework/osu.Framework.Tests/Resources/Videos/h264-hd.mp4", "avc1.640020", 3903, 16, 65050)]
    [TestCase("osu-framework/osu.Framework.Tests/Resources/Videos/h264.mov", "avc1.64001e", 500, 2, 8332)]
    [TestCase("osu-framework/osu.Framework.Tests/Resources/Videos/h264.flv", "avc1.64001e", 500, 2, 8333)]
    [TestCase("osu-framework/osu.Framework.Tests/Resources/Videos/h264.avi", "avc1.64001e", 3903, 16, 65050)]
    [TestCase("osu-framework/osu.Framework.Tests/Resources/Videos/hevc.mp4", "hev1.1.6.L90.90", 3903, 16, 65050)]
    [TestCase("osu/osu.Game.Tests/Resources/Videos/test-video.mp4", "avc1.42c00a", 57, 1, 1900)]
    public void ReadsVideo(string path, string codec, int frames, int keyFrames, int duration)
    {
        using var stream = File.OpenRead(Path.Combine(root, "upstream", path));
        var track = VideoTrack.Read(stream);

        Assert.That(track.Codec, Is.EqualTo(codec));
        Assert.That(track.Samples, Has.Count.EqualTo(frames));
        Assert.That(track.Samples.Count(s => s.IsKey), Is.EqualTo(keyFrames));
        Assert.That(track.Samples[0].IsKey);
        Assert.That(track.Duration, Is.EqualTo(duration).Within(1));
        Assert.That(track.Samples.Min(s => s.Time), Is.Zero);
        Assert.That(track.Samples.Select(s => s.Time).Distinct().Count(), Is.EqualTo(frames));

        bool annexB = track.Description == null;

        foreach (var sample in track.Samples)
        {
            byte[] data = new byte[sample.Size];
            stream.Position = sample.Offset;
            stream.ReadExactly(data);

            if (annexB)
                Assert.That(data[..3], Is.EqualTo(new byte[] { 0, 0, 1 }).Or.EqualTo(new byte[] { 0, 0, 0 }));
            else
            {
                // Units are prefixed by their length, so wrong offsets or sizes wouldn't add up.
                int position = 0;
                while (position + 4 <= data.Length)
                    position += 4 + (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(position));
                Assert.That(position, Is.EqualTo(data.Length));
            }
        }
    }

    [Test]
    public void FindsKeyFramesToSeekFrom()
    {
        using var stream = File.OpenRead(Path.Combine(root, "upstream/osu-framework/osu.Framework.Tests/Resources/Videos/h264.mp4"));
        var track = VideoTrack.Read(stream);

        Assert.That(track.KeyFrameBefore(-100), Is.Zero);

        foreach (double time in new[] { 0, 1000, 30000, 64000, 100000 })
        {
            int found = track.KeyFrameBefore(time);
            Assert.That(track.Samples[found].IsKey);
            Assert.That(track.Samples[found].Time, Is.LessThanOrEqualTo(time));
            Assert.That(track.Samples.Skip(found + 1).Where(s => s.IsKey).All(s => s.Time > time));
        }
    }

    [TestCase("osu-framework/osu.Framework.Tests/Resources/Videos/vp9.webm")]
    [TestCase("osu-framework/osu.Framework.Tests/Resources/Videos/h264.mkv")]
    public void RejectsOtherFormats(string path)
    {
        using var stream = File.OpenRead(Path.Combine(root, "upstream", path));
        Assert.Throws<NotSupportedException>(() => VideoTrack.Read(stream));
    }

    private static string findRoot()
    {
        string? directory = TestContext.CurrentContext.TestDirectory;
        while (directory != null && !File.Exists(Path.Combine(directory, "upstream.json")))
            directory = Path.GetDirectoryName(directory);
        return directory ?? throw new DirectoryNotFoundException("Couldn't find the repository.");
    }
}

using AccountingOffice.Infrastructure.Recordings;
using Microsoft.Extensions.Options;
using Xunit;
using System.Globalization;
using System.Text.Json;

namespace AccountingOffice.IntegrationTests;

internal sealed class RecordingMediaFixture : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "media-validation-" + Guid.NewGuid().ToString("N"));
    public RecordingMediaFixture() => Directory.CreateDirectory(Root);

    public async Task<byte[]> GenerateAsync(bool audio = true, bool correctDimensions = true)
    {
        var output = Path.Combine(Root, "fixture.webm");
        List<string> args = ["-nostdin", "-v", "error", "-f", "lavfi", "-i",
            correctDimensions ? "testsrc2=size=960x540:rate=12" : "testsrc2=size=640x360:rate=12"];
        if (audio) args.AddRange(["-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000"]);
        args.AddRange(["-t", "1.2", "-c:v", "libvpx", "-deadline", "realtime", "-cpu-used", "8"]);
        if (audio) args.AddRange(["-c:a", "libopus"]);
        args.AddRange(["-f", "webm", "-live", "1", "-y", output]);
        await RecordingMediaProcess.RunAsync("/usr/bin/ffmpeg", args, Root, TimeSpan.FromSeconds(30), default);
        return await File.ReadAllBytesAsync(output);
    }

    public void Dispose() => Directory.Delete(Root, true);

    public async Task CorruptOpusPacketAsync()
    {
        var path = Path.Combine(Root, "fixture.webm");
        var json = await RecordingMediaProcess.RunAsync("/usr/bin/ffprobe",
            ["-v", "error", "-fflags", "+noparse+nofillin", "-select_streams", "a:0", "-show_packets", "-show_entries", "packet=pos", "-of", "json", path],
            Root, TimeSpan.FromSeconds(10), default);
        using var document = JsonDocument.Parse(json);
        var position = int.Parse(document.RootElement.GetProperty("packets")[0].GetProperty("pos").GetString()!, CultureInfo.InvariantCulture);
        var bytes = await File.ReadAllBytesAsync(path);
        var length = 1; var mask = 128;
        while ((bytes[position] & mask) == 0) { length++; mask >>= 1; }
        Assert.Equal(0, bytes[position + length + 2] & 6); // Fixture uses an unlaced SimpleBlock.
        // Code-3 Opus packet with an impossible frame count. Container/header/size remain intact.
        bytes[position + length + 3] = 255;
        bytes[position + length + 4] = 63;
        await File.WriteAllBytesAsync(path, bytes);
    }
}

public sealed class RecordingMediaValidationTests
{
    private static FfmpegRecordingMediaValidator Validator() => new(Options.Create(new RecordingCaptureOptions()));

    [Fact]
    public async Task Real_streaming_webm_decodes_video_and_audio_to_the_end()
    {
        using var fixture = new RecordingMediaFixture();
        await fixture.GenerateAsync();
        var result = await Validator().ValidateAsync(Path.Combine(fixture.Root, "fixture.webm"), 5000, default);
        Assert.InRange(result.DurationMilliseconds, 1000, 2000);
        Assert.True(result.VideoFrames > 0); Assert.True(result.AudioFrames > 0);
    }

    [Theory]
    [InlineData("header")]
    [InlineData("truncated")]
    [InlineData("dimensions")]
    [InlineData("audio")]
    [InlineData("duration")]
    [InlineData("corrupt-audio")]
    public async Task Header_only_truncated_or_incompatible_media_is_not_approved(string reason)
    {
        using var fixture = new RecordingMediaFixture();
        var bytes = await fixture.GenerateAsync(audio: reason != "audio", correctDimensions: reason != "dimensions");
        var path = Path.Combine(fixture.Root, "fixture.webm");
        if (reason == "header") await File.WriteAllBytesAsync(path, bytes[..8]);
        if (reason == "truncated") await File.WriteAllBytesAsync(path, bytes[..(bytes.Length / 2)]);
        if (reason == "corrupt-audio") await fixture.CorruptOpusPacketAsync();
        await Assert.ThrowsAsync<InvalidRecordingMediaException>(() => Validator().ValidateAsync(path, reason == "duration" ? 100 : 5000, default));
    }

    [Fact]
    public async Task Process_deadline_terminates_a_stalled_child_without_unbounded_output()
    {
        using var fixture = new RecordingMediaFixture();
        await Assert.ThrowsAsync<TimeoutException>(() => RecordingMediaProcess.RunAsync("/bin/sh",
            ["-c", "while :; do printf 1234567890; done"], fixture.Root, TimeSpan.FromMilliseconds(150), default));
    }

    [Fact]
    public async Task Host_cancellation_stops_the_process_tree()
    {
        using var fixture = new RecordingMediaFixture();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RecordingMediaProcess.RunAsync("/bin/sh",
            ["-c", "sleep 30 & wait"], fixture.Root, TimeSpan.FromSeconds(30), cancellation.Token));
    }

    [Fact]
    public async Task Excessive_process_output_is_rejected_after_bounded_capture()
    {
        using var fixture = new RecordingMediaFixture();
        await Assert.ThrowsAsync<InvalidRecordingMediaException>(() => RecordingMediaProcess.RunAsync("/bin/sh",
            ["-c", "head -c 70000 /dev/zero"], fixture.Root, TimeSpan.FromSeconds(5), default));
    }
}

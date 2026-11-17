using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Recordings;

public sealed record RecordingMediaInspection(long DurationMilliseconds, long VideoFrames, long AudioFrames, string DecoderBuildHash = "");

public interface IRecordingMediaValidator
{
    Task<RecordingMediaInspection> ValidateAsync(string privatePath, long maximumDurationMilliseconds, CancellationToken ct);
}

public sealed class InvalidRecordingMediaException() : Exception("A mídia não passou pela validação completa.");

// Runs trusted executables with an argument list, no shell, bounded output and a wall-clock deadline.
public static class RecordingMediaProcess
{
    public static async Task<string> RunAsync(string executable, IReadOnlyList<string> arguments, string workingDirectory,
        TimeSpan timeout, CancellationToken ct)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        lifetime.CancelAfter(timeout);
        using var process = new Process { StartInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            RedirectStandardInput = true, CreateNoWindow = true, WorkingDirectory = workingDirectory,
        } };
        foreach (var argument in arguments) process.StartInfo.ArgumentList.Add(argument);
        Task<(string Text, bool Overflow)>? output = null, errors = null;
        var started = false;
        try
        {
            ct.ThrowIfCancellationRequested();
            started = process.Start();
            if (!started) throw new IOException("Não foi possível iniciar o validador de mídia.");
            process.StandardInput.Close();
            output = ReadLimitedAsync(process.StandardOutput, lifetime.Token);
            errors = ReadLimitedAsync(process.StandardError, lifetime.Token);
            await process.WaitForExitAsync(lifetime.Token);
            var stdout = await output;
            var stderr = await errors;
            if (process.ExitCode != 0 || stdout.Overflow || stderr.Overflow || !string.IsNullOrWhiteSpace(stderr.Text))
                throw new InvalidRecordingMediaException();
            return stdout.Text;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("A validação de mídia excedeu o prazo.");
        }
        finally
        {
            lifetime.Cancel();
            if (started && !process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(3)); }
                catch (TimeoutException) { }
            }
            if (output is not null) { try { await output; } catch (OperationCanceledException) { } }
            if (errors is not null) { try { await errors; } catch (OperationCanceledException) { } }
        }
    }

    private static async Task<(string Text, bool Overflow)> ReadLimitedAsync(StreamReader reader, CancellationToken ct)
    {
        const int limit = 65536;
        var text = new StringBuilder();
        var buffer = new char[1024];
        var overflow = false;
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory(), ct)) > 0)
        {
            var remaining = limit - text.Length;
            if (count > remaining) overflow = true;
            text.Append(buffer, 0, Math.Min(remaining, count));
        }
        return (text.ToString(), overflow);
    }
}

public sealed class FfmpegRecordingMediaValidator(IOptions<RecordingCaptureOptions> options) : IRecordingMediaValidator
{
    public async Task<RecordingMediaInspection> ValidateAsync(string privatePath, long maximumDurationMilliseconds, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(options.Value.ValidationTimeoutSeconds));
        try
        {
            var path = Path.GetFullPath(privatePath);
            var directory = Path.GetDirectoryName(path)!;
            var initial = await ProbeAsync(path, directory, false, deadline.Token);
            ValidateStreams(initial, false);
            var counted = await ProbeAsync(path, directory, true, deadline.Token);
            var (video, audio) = ValidateStreams(counted, true);
            var progress = await RecordingMediaProcess.RunAsync("/usr/bin/ffmpeg",
                ["-nostdin", "-v", "warning", "-xerror", "-err_detect", "explode", "-fflags", "+noparse+nofillin", "-max_alloc", "67108864",
                 "-threads", "1", "-protocol_whitelist", "file", "-format_whitelist", "matroska,webm", "-max_streams", "2", "-i", path,
                 "-map", "0:v:0", "-map", "0:a:0", "-threads", "1", "-nostats", "-stats_period", "60",
                 "-progress", "pipe:1", "-f", "null", "-"], directory,
                TimeSpan.FromSeconds(options.Value.ValidationTimeoutSeconds), deadline.Token);
            long microseconds = 0;
            foreach (var line in progress.Split('\n'))
                if (line.StartsWith("out_time_us=", StringComparison.Ordinal)
                    && long.TryParse(line[12..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
                    microseconds = Math.Max(microseconds, value);
            var milliseconds = (microseconds + 999) / 1000;
            if (milliseconds <= 0 || milliseconds > maximumDurationMilliseconds) throw new InvalidRecordingMediaException();
            var ffmpegBuild = await RecordingMediaProcess.RunAsync("/usr/bin/ffmpeg", ["-version"], directory,
                TimeSpan.FromSeconds(5), deadline.Token);
            var ffprobeBuild = await RecordingMediaProcess.RunAsync("/usr/bin/ffprobe", ["-version"], directory,
                TimeSpan.FromSeconds(5), deadline.Token);
            var buildHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ffmpegBuild + "\n" + ffprobeBuild))).ToLowerInvariant();
            return new(milliseconds, video, audio, buildHash);
        }
        catch (JsonException) { throw new InvalidRecordingMediaException(); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { throw new TimeoutException("A validação de mídia excedeu o prazo."); }
    }

    private async Task<string> ProbeAsync(string path, string directory, bool count, CancellationToken ct)
    {
        // Matroska already supplies complete packets. Skip the redundant parser, not the decoder.
        // Some FFmpeg builds report a spurious Opus parser error when count_frames flushes an empty packet.
        List<string> arguments = ["-v", "warning", "-fflags", "+noparse+nofillin", "-max_alloc", "67108864", "-threads", "1",
            "-protocol_whitelist", "file", "-format_whitelist", "matroska,webm", "-max_streams", "2",
            "-probesize", "2097152", "-analyzeduration", "5000000"];
        if (count) arguments.Add("-count_frames");
        arguments.AddRange(["-show_entries", "stream=codec_type,codec_name,width,height,sample_rate,channels,nb_read_frames", "-of", "json", path]);
        return await RecordingMediaProcess.RunAsync("/usr/bin/ffprobe", arguments, directory,
            TimeSpan.FromSeconds(options.Value.ValidationTimeoutSeconds), ct);
    }

    private static (long Video, long Audio) ValidateStreams(string json, bool requireFrames)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("streams", out var streams) || streams.GetArrayLength() != 2)
            throw new InvalidRecordingMediaException();
        long video = 0, audio = 0;
        var videos = 0; var audios = 0;
        foreach (var stream in streams.EnumerateArray())
        {
            var type = Text(stream, "codec_type");
            var codec = Text(stream, "codec_name");
            if (type == "video" && codec == "vp8" && Number(stream, "width") == 960 && Number(stream, "height") == 540)
            { videos++; video = Number(stream, "nb_read_frames"); }
            else if (type == "audio" && codec == "opus" && Number(stream, "sample_rate") == 48000 && Number(stream, "channels") is 1 or 2)
            { audios++; audio = Number(stream, "nb_read_frames"); }
            else throw new InvalidRecordingMediaException();
        }
        if (videos != 1 || audios != 1 || (requireFrames && (video <= 0 || audio <= 0)))
            throw new InvalidRecordingMediaException();
        return (video, audio);
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    private static long Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value)
        && long.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : 0;
}

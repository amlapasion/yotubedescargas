using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Yotube;

record Track(string Id, string Ext, string Video, string Audio, int Width, int Height, double Fps, string Range, double Bytes, string Protocol)
{
    public int Resolution => Math.Min(Width, Height);
    public bool HasVideo => Video is not ("" or "none" or "unknown");
    public bool HasAudio => Audio is not ("" or "none" or "unknown");
    public bool Avc => Video.StartsWith("avc1") || Video == "h264";
    public bool Direct => Protocol is "https" or "http";
    public bool Aac => Audio.StartsWith("mp4a.40.") || Audio == "aac";
    public bool NeedsVideoConversion => !Avc || Range is not ("" or "SDR");

    string CodecName => Video.Split('.')[0].ToLowerInvariant() switch
    {
        "avc1" or "h264" => "H.264",
        "av01" or "av1" => "AV1",
        "vp09" or "vp9" => "VP9",
        "vp8" or "vp08" => "VP8",
        "hev1" or "hvc1" or "hevc" or "h265" => "H.265 (HEVC)",
        "" or "unknown" => "Códec por verificar",
        _ => Video
    };

    public string Label
    {
        get
        {
            string action = Video is "" or "unknown" ? "Se comprobará al descargar" :
                NeedsVideoConversion ? "Convertir a H.264" : "Copia directa para Premiere";
            string range = Range == "" ? "" : $" · {Range}";
            return $"{CodecName} · {action} · {Ext.ToUpperInvariant()}{range} · ID {Id}";
        }
    }
    public override string ToString() => Label;
}

record Media(string Id, string Title, string Url, string Thumbnail, double Duration, Track[] Tracks, int PlaylistIndex = 0)
{
    public bool Instagram => Engine.IsInstagram(Url);
    public Track[] Videos => Tracks.Reverse().Where(t => Instagram
        ? t.HasVideo || (t.Direct && t.Ext == "mp4" && t.Video != "none")
        : t.HasVideo && t.Resolution >= 1080)
        .OrderByDescending(t => t.Resolution).ThenByDescending(t => t.Fps).ThenByDescending(t => t.Avc && t.Range is "" or "SDR")
        .ThenByDescending(t => t.Direct).ToArray();
    public Track? Audio => Tracks.LastOrDefault(t => t.Video == "none" && t.HasAudio);
}

record Options(string Folder, string AudioMode, int Resolution, double Fps, string? TrackId);
record Transfer(string Stage, string Detail = "", int? Percent = null, string Eta = "");
record Analysis(Media Info, Media[]? Entries);

record Plan(Track? Video, Track? Audio, bool EmbeddedAudio, string Extension, bool ConvertVideo, bool ConvertAudio)
{
    public double InputBytes => Video is null ? Audio!.Bytes :
        EmbeddedAudio || Audio is null ? Video.Bytes :
        Video.Bytes > 0 && Audio.Bytes > 0 ? Video.Bytes + Audio.Bytes : 0;
    public double OutputBytes(double duration) => ConvertVideo ? 0 :
        ConvertAudio && duration > 0 && (Video is null || Video.Bytes > 0)
            ? (Video?.Bytes ?? 0) + duration * (Extension == "mp3" ? 190_000 : 256_000) / 8
            : InputBytes;
    public string SizeLabel(double duration) => OutputBytes(duration) is > 0 and var bytes ? "≈ " + FormatBytes(bytes) :
        InputBytes > 0 ? "≈ " + FormatBytes(InputBytes) + " de descarga" : "Sin estimación";
    public static string FormatBytes(double bytes) => bytes >= 1L << 30 ? $"{bytes / (1L << 30):0.##} GB" :
        bytes >= 1L << 20 ? $"{bytes / (1L << 20):0.#} MB" : $"{bytes / 1024:0.#} KB";

    public string Description => $"{Extension.ToUpperInvariant()} · " +
        (Video is null ? "" : $"{Video.Resolution}p / {Video.Fps:0.##} fps · ") +
        (ConvertVideo || ConvertAudio
            ? $"Conversión de {(ConvertVideo && ConvertAudio ? "vídeo y audio" : ConvertVideo ? "vídeo" : "audio")}"
            : "Pistas originales");
}

sealed class SkipException(string message) : Exception(message);

sealed class Engine
{
    readonly string folder;
    static readonly Regex VideoId = new(@"^[A-Za-z0-9_-]{11}$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    static readonly Regex ListId = new(@"^[A-Za-z0-9_-]+$", RegexOptions.NonBacktracking);
    static readonly Assembly Assembly = typeof(Engine).Assembly;

    public Engine(string? profile = null)
    {
        using var manifest = Assembly.GetManifestResourceStream("bundle.txt")!;
        var hash = Convert.ToHexString(SHA256.HashData(manifest))[..16];
        folder = Path.Combine(profile ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YOTUBE DESCARGAS"), "herramientas", hash);
    }

    string Tool(string name) => Path.Combine(folder, name + ".exe");

    public async Task Initialize()
    {
        Directory.CreateDirectory(folder);
        foreach (var name in new[] { "yt-dlp", "ffmpeg", "ffprobe", "deno" })
        {
            string target = Tool(name);
            if (File.Exists(target)) continue;
            string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await using (var output = File.Create(temp))
                await using (var raw = Assembly.GetManifestResourceStream(name + ".exe.gz")!)
                await using (var input = new GZipStream(raw, CompressionMode.Decompress))
                    await input.CopyToAsync(output);
                try { File.Move(temp, target); }
                catch (IOException) when (File.Exists(target)) { }
            }
            finally { File.Delete(temp); }
        }
    }

    public static bool IsInstagram(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IdnHost is "instagram.com" or "www.instagram.com" or "m.instagram.com";

    public static (string? Video, string? Playlist) ParseUrl(string value)
    {
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") || !uri.IsDefaultPort || uri.UserInfo.Length != 0)
            throw new ArgumentException("Pega un enlace válido de YouTube o Instagram.");
        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (IsInstagram(value.Trim()))
        {
            if (parts.Length >= 3 && parts[0] != "share" && parts[1] is "p" or "reel" or "reels" or "tv")
                parts = parts[1..];
            if (parts is [("p" or "reel" or "reels" or "tv") and var type, var code, ..] &&
                (parts.Length == 2 || parts is [_, _, "embed"]) &&
                code is not ("audio" or "embed") && code.Length <= 80 && ListId.IsMatch(code))
                return ($"https://www.instagram.com/{(type == "reels" ? "reel" : type)}/{code}/", null);
            throw new ArgumentException("Pega el enlace de un Reel o una publicación de vídeo de Instagram.");
        }
        if (uri.IdnHost is not ("youtube.com" or "www.youtube.com" or "m.youtube.com" or "music.youtube.com" or "youtu.be"))
            throw new ArgumentException("Pega un enlace válido de YouTube o Instagram.");
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        string? id = uri.IdnHost == "youtu.be" ? parts.FirstOrDefault() :
            uri.AbsolutePath == "/watch" ? query["v"] :
            parts is ["shorts" or "live" or "embed", var segment] ? segment : null;
        string? list = query["list"];
        string? videoUrl = id is not null && VideoId.IsMatch(id) ? Watch(id) : null;
        string? listUrl = list is not null && ListId.IsMatch(list) ? "https://www.youtube.com/playlist?list=" + list : null;
        if (videoUrl is null && listUrl is null)
            throw new ArgumentException("El enlace debe apuntar a un vídeo, Short o lista de reproducción.");
        return (videoUrl, listUrl);
    }

    static string Watch(string id) => "https://www.youtube.com/watch?v=" + id;
    static string Str(JsonElement e, string key) => e.TryGetProperty(key, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString()! : "";
    static double Num(JsonElement e, string key) => e.TryGetProperty(key, out var p) && p.ValueKind == JsonValueKind.Number ? p.GetDouble() : 0;
    static Media ReadMedia(JsonElement e, string url)
    {
        var tracks = e.TryGetProperty("formats", out var formats) && formats.ValueKind == JsonValueKind.Array
            ? formats.EnumerateArray().Select(t => new Track(Str(t, "format_id"), Str(t, "ext"), Str(t, "vcodec"),
                Str(t, "acodec"), (int)Num(t, "width"), (int)Num(t, "height"), Num(t, "fps"), Str(t, "dynamic_range"),
                Num(t, "filesize") is > 0 and var bytes ? bytes :
                Num(t, "filesize_approx") is > 0 and var approx ? approx :
                Num(t, "tbr") * Num(e, "duration") * 125, Str(t, "protocol")))
                .Where(t => Regex.IsMatch(t.Id, @"^[A-Za-z0-9_.-]+$") && !t.Id.StartsWith('-')).ToArray()
            : [];
        return new(Str(e, "id"), Str(e, "title"), url, Str(e, "thumbnail"), Num(e, "duration"), tracks,
            IsInstagram(url) ? (int)Num(e, "playlist_index") : 0);
    }

    public async Task<Analysis> Inspect(string url, bool playlist, CancellationToken token)
    {
        bool instagram = IsInstagram(url);
        string json;
        try
        {
            json = await Yt(["--dump-single-json", "--skip-download",
                .. instagram ? new[] { "--yes-playlist", "--ignore-errors" } :
                playlist ? ["--flat-playlist", "--yes-playlist"] : ["--no-playlist"], "--", url], token);
        }
        catch (InvalidOperationException ex) when (instagram)
        {
            throw new InvalidOperationException("Instagram no pudo proporcionar este vídeo. " +
                "Comprueba que el enlace se abre en una ventana privada sin iniciar sesión.\n" + ex.Message, ex);
        }
        if (instagram && string.IsNullOrWhiteSpace(json))
            throw new InvalidOperationException("Instagram no devolvió un vídeo. Comprueba que la publicación es de vídeo y se abre sin iniciar sesión.");
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var info = ReadMedia(root, url);
        if (instagram)
        {
            if (root.TryGetProperty("entries", out var slides) && slides.ValueKind == JsonValueKind.Array)
            {
                var clips = slides.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object)
                    .Select(e => ReadMedia(e, url))
                    .Where(m => m.PlaylistIndex > 0 && m.Videos.Length > 0 && ListId.IsMatch(m.Id)).ToArray();
                if (clips.Length > 0) return new(info, clips);
            }
            if (info.Videos.Length == 0) throw new InvalidOperationException("La publicación no contiene vídeos disponibles.");
            return new(info, null);
        }
        if (!playlist) return new(info, null);
        var entries = root.GetProperty("entries").EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.Object)
            .Select(item => ReadMedia(item, Watch(Str(item, "id"))))
            .Where(item => VideoId.IsMatch(item.Id)).ToArray();
        return new(info, entries);
    }

    public static Plan Select(Media media, Options options)
    {
        if (options.AudioMode != "")
        {
            var audio = media.Audio ?? throw new SkipException("No se encontró una pista de solo audio.");
            return options.AudioMode switch
            {
                "MP3" => new(null, audio, false, "mp3", false, audio.Audio != "mp3"),
                "M4A (AAC)" => new(null, audio, false, "m4a", false, !audio.Aac),
                _ => new(null, audio, false, audio.Ext, false, false)
            };
        }
        var video = media.Videos.FirstOrDefault(track =>
            (options.Resolution == 0 || track.Resolution == options.Resolution) &&
            (options.TrackId is null || (track.Id == options.TrackId && track.Fps == options.Fps)))
            ?? throw new SkipException(options.Resolution == 0
                ? (media.Instagram ? "No hay vídeo disponible en Instagram." : "No hay vídeo en 1080p o superior.")
                : $"El formato elegido ({options.Resolution}p) no está disponible.");
        bool embedded = video.HasAudio || (media.Instagram && video.Direct && video.Audio != "none");
        var sound = embedded ? video : media.Tracks.LastOrDefault(t => t.Video == "none" && t.Aac && t.Direct)
            ?? media.Audio;
        if (sound is null && !media.Instagram)
            throw new SkipException("No se encontró audio para acompañar al vídeo.");
        return new(video, sound, embedded, "mp4", video.NeedsVideoConversion, sound is { Aac: false });
    }

    public async Task<string> Download(Media media, Options options, Action<Transfer> report, CancellationToken token)
    {
        var plan = Select(media, options);
        var stage = Path.Combine(options.Folder, ".yotube-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            string output = await DownloadSource(media, plan, Path.Combine(stage, "descarga"), report, token);
            if (media.Instagram && plan.Video is not null)
            {
                using var probe = JsonDocument.Parse(await Probe(output, token));
                var streams = probe.RootElement.GetProperty("streams").EnumerateArray().ToArray();
                var picture = streams.FirstOrDefault(e => Str(e, "codec_type") == "video");
                if (picture.ValueKind == JsonValueKind.Undefined) throw new InvalidDataException("La publicación no devolvió una pista de vídeo.");
                var audio = streams.FirstOrDefault(e => Str(e, "codec_type") == "audio");
                bool hdr = Str(picture, "color_transfer") is "smpte2084" or "arib-std-b67";
                plan = plan with
                {
                    Video = hdr ? plan.Video with { Range = "HDR" } : plan.Video,
                    ConvertVideo = Str(picture, "codec_name") != "h264" || Str(picture, "pix_fmt") != "yuv420p" || hdr,
                    ConvertAudio = audio.ValueKind != JsonValueKind.Undefined && Str(audio, "codec_name") != "aac"
                };
            }
            if (plan.ConvertVideo || plan.ConvertAudio ||
                !Path.GetExtension(output).Equals("." + plan.Extension, StringComparison.OrdinalIgnoreCase))
            {
                string phase = plan.ConvertVideo || plan.ConvertAudio ? "Convirtiendo" : "Preparando archivo";
                report(new(phase));
                string final = Path.Combine(stage, "salida." + plan.Extension);
                await ConvertFile(output, final, plan, media.Duration, report, phase, token);
                output = final;
            }
            token.ThrowIfCancellationRequested();

            string name = string.Concat(media.Title.Select(c => char.IsControl(c) || Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            name = string.Concat(name.EnumerateRunes().Take(100).Select(r => r.ToString())).Trim(' ', '.');
            if (Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])\s*(\.|$)", RegexOptions.IgnoreCase))
                name = "_" + name;
            name = $"{(name.Length == 0 ? "YouTube" : name)} [{media.Id}]";
            for (int copy = 1; ; copy++)
            {
                var destination = Path.Combine(options.Folder, name + (copy == 1 ? "" : $" ({copy})") + "." + plan.Extension);
                try { File.Move(output, destination); return destination; }
                catch (IOException) when (File.Exists(destination)) { }
            }
        }
        finally
        {
            try { Directory.Delete(stage, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    async Task<string> DownloadSource(Media media, Plan plan, string template, Action<Transfer> report, CancellationToken token)
    {
        const string stage = "Descargando";
        report(new(stage));
        bool merge = plan.Video is not null && !plan.EmbeddedAudio && plan.Audio is not null;
        string selector = merge ? plan.Video!.Id + "+" + plan.Audio!.Id : plan.Video?.Id ?? plan.Audio!.Id;
        var downloaded = new Dictionary<string, double>();
        string result = await Yt([
            .. media.PlaylistIndex > 0
                ? new[] { "--yes-playlist", "--playlist-items", media.PlaylistIndex.ToString(CultureInfo.InvariantCulture), "--match-filter", "id = " + media.Id }
                : ["--no-playlist"],
            "--no-overwrites", "--windows-filenames", "--newline",
            "--concurrent-fragments", "4", "--progress", "--progress-delta", "0.5",
            "--progress-template", "download:PROGRESO|%(info.format_id)s|%(progress.downloaded_bytes)s|%(progress.speed)s|%(progress.eta)s|%(progress.total_bytes,progress.total_bytes_estimate)s",
            "--progress-template", "postprocess:UNION|%(progress.status)s",
            "--print", "after_move:ARCHIVO|%(filepath)s",
            .. merge ? new[] { "--merge-output-format", plan.ConvertVideo || plan.ConvertAudio ? "mkv" : "mp4" } : [],
            "-f", selector, "-o", template.Replace("%", "%%") + ".%(ext)s", "--", media.Url], token, line =>
        {
            if (line.StartsWith("UNION|")) { report(new("Uniendo pistas")); return; }
            var parts = line.Split('|');
            if (parts is not ["PROGRESO", var id, var bytes, var rate, var remaining, var trackTotal]) return;
            static double Value(string value) =>
                double.TryParse(value, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number) ? number : 0;
            lock (downloaded)
            {
                double speed = Value(rate);
                downloaded[id] = Value(bytes);
                double total = merge ? plan.InputBytes : Value(trackTotal);
                double done = downloaded.Values.Sum();
                double eta = total > 0 && speed > 0 ? Math.Max(0, total - done) / speed : Value(remaining);
                int? percent = total > 0 ? (int)Math.Clamp(done / total * 100, 0, 100) : null;
                report(new(stage, speed > 0 ? Plan.FormatBytes(speed) + "/s" : "", percent,
                    eta > 0 ? FormatEta(eta) : ""));
            }
        });
        return result.Split('\n').Select(l => l.TrimEnd('\r')).Last(l => l.StartsWith("ARCHIVO|"))[8..];
    }

    static string FormatEta(double seconds) =>
        TimeSpan.FromSeconds(Math.Clamp(Math.Ceiling(seconds), 0, 86400)).ToString(@"hh\:mm\:ss");

    async Task ConvertFile(string input, string output, Plan plan, double duration,
        Action<Transfer> report, string phase, CancellationToken token)
    {
        List<string> args = ["-nostdin", "-hide_banner", "-loglevel", "error", "-n", "-progress", "pipe:1", "-i", input];
        if (plan.Video is not null)
        {
            args.AddRange(["-map", "0:v:0", "-c:v", plan.ConvertVideo ? "libx264" : "copy"]);
            if (plan.ConvertVideo)
            {
                if (plan.Video.Range.StartsWith("HDR") || plan.Video.Range == "HLG")
                    args.AddRange(["-vf", "zscale=t=linear:npl=100,format=gbrpf32le,zscale=p=bt709,tonemap=mobius,zscale=t=bt709:m=bt709:r=tv,format=yuv420p"]);
                args.AddRange(["-pix_fmt", "yuv420p", "-preset", "veryfast", "-crf", "18", "-threads", "4", "-fps_mode", "passthrough"]);
            }
        }
        args.AddRange(["-map", plan.Video is null ? "0:a:0" : "0:a:0?", "-c:a", plan.ConvertAudio ? (plan.Extension == "mp3" ? "libmp3lame" : "aac") : "copy"]);
        if (plan.ConvertAudio) args.AddRange(plan.Extension == "mp3" ? ["-q:a", "2"] : ["-b:a", "256k"]);
        args.Add(output);
        var elapsed = Stopwatch.StartNew();
        await Run(Tool("ffmpeg"), args, token, line =>
        {
            if (duration <= 0 || !line.StartsWith("out_time_us=") || !long.TryParse(line[12..], out var time) || time <= 0) return;
            double processed = time / 1_000_000d;
            double eta = elapsed.Elapsed.TotalSeconds * Math.Max(0, duration - processed) / processed;
            report(new(phase, "", (int)Math.Clamp(processed / duration * 100, 0, 100), FormatEta(eta)));
        });
    }

    public Task<string> Version(CancellationToken token) => Yt(["--version"], token);
    public Task<string> Update(CancellationToken token) => Yt(["--update"], token);
    public Task<string> Probe(string file, CancellationToken token) =>
        Run(Tool("ffprobe"), ["-v", "error", "-show_streams", "-of", "json", file], token);

    Task<string> Yt(string[] args, CancellationToken token, Action<string>? line = null) =>
        Run(Tool("yt-dlp"), ["--ignore-config", "--no-plugin-dirs", "--encoding", "utf-8",
            "--ffmpeg-location", folder, "--js-runtimes", "deno:" + Tool("deno"), ..args], token, line);

    static async Task<string> Run(string executable, IEnumerable<string> args, CancellationToken token, Action<string>? line = null)
    {
        token.ThrowIfCancellationRequested();
        using var process = new Process();
        process.StartInfo = new(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string arg in args) process.StartInfo.ArgumentList.Add(arg);
        process.Start();
        using var registration = token.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(true); }
            catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
        });
        async Task<string> Read(StreamReader reader)
        {
            StringBuilder buffer = new();
            while (await reader.ReadLineAsync().ConfigureAwait(false) is { } entry)
            {
                line?.Invoke(entry);
                if (!entry.StartsWith("PROGRESO|")) buffer.AppendLine(entry);
            }
            return buffer.ToString();
        }
        var stdout = Read(process.StandardOutput);
        var stderr = Read(process.StandardError);
        await Task.WhenAll(process.WaitForExitAsync(), stdout, stderr).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (process.ExitCode != 0)
        {
            string detail = stderr.Result.Trim();
            if (detail == "") detail = stdout.Result.Trim();
            throw new InvalidOperationException(detail.Length == 0 ? $"La herramienta terminó con código {process.ExitCode}." : detail);
        }
        return stdout.Result;
    }
}


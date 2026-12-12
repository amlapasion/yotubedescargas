using System.Text.Json;



namespace Yotube;



static class Verification

{

    public static async Task Run(string output, bool instagramOnly)

    {

        output = Path.GetFullPath(output);

        Directory.CreateDirectory(output);

        var log = Path.Combine(output, "verificacion.txt");

        void Note(string line) => File.AppendAllText(log, line + Environment.NewLine);

        File.WriteAllText(log, "");

        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(8));

        var token = limit.Token;

        var engine = new Engine(Path.Combine(output, "perfil"));

        await engine.Initialize();

        Note("yt-dlp " + (await engine.Version(token)).Trim());

        async Task Test(string name, Func<Task> check)

        {

            try { await check(); Note("OK " + name); }

            catch (Exception ex) { Note("ERROR " + name + " · " + ex.Message); Environment.ExitCode = 1; }

        }

        async Task<Media> Video(string url) => (await engine.Inspect(Engine.ParseUrl(url).Video!, false, token)).Info;

        async Task Download(Media media, Options options, Action<JsonElement[]> check)

        {

            var path = await engine.Download(media, options, _ => { }, token);

            using var doc = JsonDocument.Parse(await engine.Probe(path, token));

            var streams = doc.RootElement.GetProperty("streams").EnumerateArray().ToArray();

            check(streams);

            Note(Path.GetFileName(path) + " · " + string.Join(", ", streams.Select(s => s.GetProperty("codec_name").GetString())));

        }

        static void Require(bool ok, string detail)

        {

            if (!ok) throw new InvalidDataException(detail);

        }

        Options original = new(output, "Original", 0, 0, null);

        Options video = original with { AudioMode = "", Resolution = 1080 };

        if (!instagramOnly)
        {
            Media? shortClip = null;

            await Test("Short vertical y MP4 para Premiere", async () =>

            {

                shortClip = await Video("https://www.youtube.com/shorts/e24YrHZbNjE");

                var track = shortClip.Videos.FirstOrDefault(t => t.Height > t.Width);

                Require(track is not null, "El Short de prueba no ofreció una pista vertical de 1080p o más.");

                var chosen = track!;

                await Download(shortClip, video with { Resolution = chosen.Resolution, Fps = chosen.Fps, TrackId = chosen.Id }, streams =>

                {

                    var picture = streams.Single(s => s.GetProperty("codec_type").GetString() == "video");

                    Require(picture.GetProperty("codec_name").GetString() == "h264", "Se esperaba H.264.");

                    Require(picture.GetProperty("width").GetInt32() == chosen.Width &&

                        picture.GetProperty("height").GetInt32() == chosen.Height, "Se esperaba el tamaño original.");

                    Require(streams.Any(s => s.GetProperty("codec_name").GetString() == "aac"), "Se esperaba AAC.");

                });

            });

            await Test("Vídeo individual en 1080p y audio en el mismo archivo", async () =>

            {

                var media = await Video("https://www.youtube.com/watch?v=aqz-KE-bpKQ");

                var track = media.Videos.First(t => t.Resolution == 1080 && t.Avc && t.Direct);

                await Download(media, video with { Fps = track.Fps, TrackId = track.Id }, streams =>

                {

                    var picture = streams.Single(s => s.GetProperty("codec_type").GetString() == "video");

                    Require(picture.GetProperty("height").GetInt32() == 1080, "Se esperaba 1080p.");

                    Require(streams.Any(s => s.GetProperty("codec_type").GetString() == "audio"), "Falta el audio.");

                });

            });

            await Test("Por debajo de 1080p se omite vídeo y se descarga solo audio", async () =>

            {

                var media = await Video("https://www.youtube.com/watch?v=jNQXAC9IVRw");

                Require(media.Videos.Length == 0, "El vídeo de prueba ahora ofrece 1080p.");

                try { Engine.Select(media, video); throw new InvalidDataException("La selección debía omitirse."); }

                catch (SkipException) { }

                foreach (string format in new[] { "Original", "MP3", "M4A (AAC)" })

                    await Download(media, original with { AudioMode = format }, streams =>

                        Require(streams is [var stream] && stream.GetProperty("codec_type").GetString() == "audio", "Se esperaba solo audio."));

            });

            await Test("Lista plana y descarga parcial de un elemento", async () =>

            {

                var playlist = await engine.Inspect("https://www.youtube.com/playlist?list=UUz75RVbH8q2jdBJ4SnwuZZQ", true, token);

                Require(playlist.Entries is { Length: > 1 }, "Se esperaban varios elementos.");

                var subset = playlist.Entries!.Take(8).OrderBy(item => item.Duration > 0 ? item.Duration : double.MaxValue).Take(1).ToArray();

                Require(subset[0].Tracks.Length == 0, "Se esperaba carga inicial plana.");

                var selected = await Video(subset[0].Url);

                await Download(selected, original, streams =>

                    Require(streams is [var stream] && stream.GetProperty("codec_type").GetString() == "audio", "Se esperaba solo audio."));

                Note($"Se procesó 1 de {playlist.Entries!.Length} elementos.");

            });

            await Test("Cancelación durante una tarea y limpieza de temporales", async () =>

            {

                var media = shortClip ?? await Video("https://www.youtube.com/watch?v=jNQXAC9IVRw");

                using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token);

                int files = Directory.GetFiles(output).Length;

                try

                {

                    await engine.Download(media, original, progress =>

                    {

                        if (progress.Stage == "Descargando") cancel.CancelAfter(600);

                    }, cancel.Token);

                    throw new InvalidDataException("Se esperaba cancelación.");

                }

                catch (OperationCanceledException) when (cancel.IsCancellationRequested)

                {

                    Require(Directory.GetFiles(output).Length == files, "Apareció un archivo tras cancelar.");

                    Require(!Directory.EnumerateDirectories(output, ".yotube-*").Any(), "Quedaron archivos temporales.");

                }

            });

        }
        await Test("Reel de Instagram por debajo de 1080p con vídeo y audio", async () =>

        {

            var reel = await Video("https://www.instagram.com/reels/Cop84x6u7CP/?igsh=prueba");

            Require(reel.Instagram && reel.Videos[0].Resolution == 720, "Se esperaba un Reel de 720p.");

            await Download(reel, video with { Resolution = 0 }, streams =>

            {

                Require(streams.Any(s => s.GetProperty("codec_name").GetString() == "h264"), "Se esperaba H.264.");

                Require(streams.Any(s => s.GetProperty("codec_name").GetString() == "aac"), "Se esperaba AAC.");

            });

        });

        await Test("Carrusel de Instagram con selección de un vídeo", async () =>

        {

            string url = Engine.ParseUrl("https://www.instagram.com/p/BQ0eAlwhDrw/").Video!;

            var carousel = await engine.Inspect(url, false, token);

            Require(carousel.Entries is { Length: 3 }, "Se esperaban tres vídeos.");

            var selected = carousel.Entries![1];

            Require(selected.PlaylistIndex == 2, "Se esperaba el segundo vídeo.");

            await Download(selected, video with { Resolution = 0 }, streams =>

                Require(streams.Any(s => s.GetProperty("codec_name").GetString() == "h264"), "Se esperaba H.264."));

        });

        await Test("Publicación de Instagram sin pista de audio", async () =>

        {

            var post = await Video("https://www.instagram.com/p/aye83DjauH/");

            await Download(post, video with { Resolution = 0 }, streams =>

                Require(streams is [var stream] && stream.GetProperty("codec_name").GetString() == "h264",

                    "Se esperaba únicamente la pista de vídeo original."));

        });

        Note("FIN");

    }

}


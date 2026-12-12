using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace Yotube;

static class AppUpdate
{
    const string Repo = "amlapasion/yotubedescargas";
    const string Installer = "Instalar-YOTUBE-DESCARGAS.exe";
    static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(15) };
    public static readonly Version Current = typeof(AppUpdate).Assembly.GetName().Version!;

    static AppUpdate() => Client.DefaultRequestHeaders.UserAgent.ParseAdd($"YotubeDescargas/{Current}");

    public static async Task<bool> Check(Form owner, Action<string> status, CancellationToken token)
    {
        status("Consultando GitHub…");
        using var response = await Client.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest", token);
        if (response.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Unauthorized
            or System.Net.HttpStatusCode.Forbidden)
        {
            token.ThrowIfCancellationRequested();
            string releasePath = $"/{Repo}/releases/latest";
            string login = "https://github.com/login?return_to=" + Uri.EscapeDataString(releasePath);
            status("Consulta la última versión en GitHub.");
            if (MessageBox.Show(owner,
                $"Versión instalada {Current.ToString(3)}\n\nGitHub no permite consultar la versión públicamente. " +
                "Si el repositorio es privado, inicia sesión con una cuenta que tenga acceso.\n\n" +
                $"En la página de la última versión, descarga {Installer}, cierra la aplicación y abre el instalador.\n\n" +
                "¿Abrir GitHub en el navegador?",
                "Acceso a GitHub", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                Process.Start(new ProcessStartInfo(login) { UseShellExecute = true });
            return false;
        }
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(token));
        var release = json.RootElement;
        string tag = release.GetProperty("tag_name").GetString()!;
        if (!tag.StartsWith('v') || !Version.TryParse(tag[1..], out var latest) || latest.Build < 0)
            throw new InvalidDataException("La versión publicada tiene un formato desconocido.");
        if (latest <= Current)
        {
            status($"YOTUBE DESCARGAS {Current.ToString(3)} está al día.");
            return false;
        }
        var asset = release.GetProperty("assets").EnumerateArray()
            .FirstOrDefault(a => a.GetProperty("name").GetString() == Installer);
        if (asset.ValueKind == JsonValueKind.Undefined ||
            !asset.TryGetProperty("digest", out var digest) || digest.GetString() is not string hash ||
            !hash.StartsWith("sha256:") || hash.Length != 71)
            throw new InvalidDataException("GitHub aún no ofrece un instalador verificable. Inténtalo más tarde.");
        long size = asset.GetProperty("size").GetInt64();
        token.ThrowIfCancellationRequested();
        if (MessageBox.Show(owner, $"Versión instalada {Current.ToString(3)}\nNueva versión {latest} ({Plan.FormatBytes(size)})\n\n" +
            "¿Descargar e instalar ahora? Se cerrará la aplicación y se vaciará la cola.",
            "Actualizar YOTUBE DESCARGAS", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            status($"Versión {latest} disponible.");
            return false;
        }
        string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "YOTUBE DESCARGAS", "actualizaciones");
        Directory.CreateDirectory(cache);
        string file = Path.Combine(cache, $"{Guid.NewGuid():N}.exe");
        bool launched = false;
        try
        {
            using var download = await Client.GetAsync($"https://github.com/{Repo}/releases/download/{tag}/{Installer}",
                HttpCompletionOption.ResponseHeadersRead, token);
            download.EnsureSuccessStatusCode();
            await using var stream = await download.Content.ReadAsStreamAsync(token);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true))
            {
                byte[] buffer = new byte[131072];
                int count;
                while ((count = await stream.ReadAsync(buffer, token)) > 0)
                {
                    sha.AppendData(buffer, 0, count);
                    await output.WriteAsync(buffer.AsMemory(0, count), token);
                    status($"Descargando actualización · {output.Position * 100 / size}%");
                }
                if (output.Length != size || !Convert.ToHexString(sha.GetHashAndReset()).Equals(hash[7..], StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("El instalador no coincide con el hash SHA-256 publicado por GitHub.");
            }
            token.ThrowIfCancellationRequested();
            using var process = Process.Start(new ProcessStartInfo(file)
            {
                UseShellExecute = false, ArgumentList = { "/UPDATE" }
            }) ?? throw new IOException("No se pudo iniciar el instalador.");
            launched = true;
            return true;
        }
        finally { if (!launched) File.Delete(file); }
    }
}

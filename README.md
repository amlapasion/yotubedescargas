# YOTUBE DESCARGAS

Aplicación independiente de Windows Forms para Windows x64. Abre `release\Instalar-YOTUBE-DESCARGAS.exe` para instalarla en tu perfil. El instalador crea accesos en el escritorio y el menú Inicio, y registra la desinstalación en Configuración de Windows.

La versión portátil está disponible en `release\YOTUBE-DESCARGAS.exe`. Las dos versiones extraen y reutilizan las herramientas en `%LOCALAPPDATA%\YOTUBE DESCARGAS\herramientas`. La actualización de yt-dlp se aplica a esa copia del perfil.

## Uso

1. Pega uno o varios enlaces de YouTube o Instagram, uno por línea, y pulsa **Analizar y añadir**. Puedes añadir más enlaces en cualquier momento o importar una lista de reproducción y marcar solo algunos de sus vídeos.
2. Elige la carpeta de destino. **Vídeo + audio** crea un solo MP4 por vídeo, con H.264 y AAC para Premiere. Se copian las pistas compatibles conservando resolución y FPS. Si eliges HDR, se convierte a SDR para la salida.
3. En YouTube elige la calidad a partir de 1080p. En Instagram se aceptan las resoluciones disponibles, también por debajo de 1080p. En un vídeo individual puedes elegir también la variante de origen. En una cola, la calidad fija exige la resolución exacta y selecciona los FPS más altos disponibles.
4. Consulta **Tamaño aprox.**. Para una lista recién cargada, **Calcular tamaños** consulta los formatos de los vídeos seleccionados. Si se recodifica el vídeo, se muestra el peso estimado de la descarga y el tamaño real del MP4 al terminar.
5. Pulsa **Descargar selección**. Se procesan hasta tres elementos simultáneamente. Durante la transferencia y la conversión, cada fila muestra su propio tiempo restante cuando se puede estimar. **Cancelar** detiene la cola y **Reintentar fallidos** recupera las opciones guardadas.
6. **Solo audio** conserva las opciones **Original**, **MP3** y **M4A (AAC)**.

Los formatos compatibles con Premiere se priorizan dentro de cada resolución y FPS. Una sola ejecución de yt-dlp por descarga selecciona vídeo y audio juntos y coordina la unión cuando YouTube los sirve en pistas separadas. Las descargas con fragmentos usan hasta cuatro en paralelo. Los nombres repetidos reciben un sufijo numérico.

## Recompilación

Con el SDK de .NET 10, NSIS y acceso a GitHub y NuGet, ejecuta desde esta carpeta:

```powershell
powershell -NoProfile -File .\compilar.ps1
& "C:\Program Files (x86)\NSIS\makensis.exe" .\installer\instalar.nsi
```

El primer comando verifica las herramientas fijadas y genera el ejecutable portátil. El segundo genera `release\Instalar-YOTUBE-DESCARGAS.exe`.

## Componentes distribuidos

- yt-dlp 2026.11.23, ejecutable autónomo oficial con EJS y sus dependencias empaquetadas. [Publicación y código](https://github.com/yt-dlp/yt-dlp/releases/tag/2026.11.23) · [Requisitos de YouTube](https://github.com/yt-dlp/yt-dlp/wiki/EJS)
- Deno 2.9.8, runtime JavaScript que utiliza el solucionador EJS. [Publicación, código y licencia](https://github.com/denoland/deno/releases/tag/v2.9.8)
- FFmpeg y ffprobe 9.0.1 de Gyan, compilación completa GPL v3 o posterior. [Binarios, configuración y referencia del código fuente](https://github.com/GyanD/codexffmpeg/releases/tag/9.0.1) · [Código de FFmpeg](https://github.com/FFmpeg/FFmpeg/tree/n9.0.1)
- Runtime .NET Desktop 10, autocontenido. [Publicación de archivo único](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview) · [Código y licencia](https://github.com/dotnet/winforms)

## Verificación

En una copia portátil, el modo interno `--verificar <carpeta>` comprueba descargas de YouTube y escribe `verificacion.txt` junto a las muestras. Utiliza una ruta de salida corta, por ejemplo una carpeta en el perfil de usuario. Para el uso normal basta con abrir el ejecutable.


## Actualizaciones

[Descargar el instalador más reciente](https://github.com/amlapasion/yotubedescargas/releases/latest/download/Instalar-YOTUBE-DESCARGAS.exe)

Pulsa **Comprobar actualizaciones** y confirma si quieres instalar la nueva versión. El programa comprueba el SHA-256 del instalador publicado por GitHub antes de ejecutarlo. La actualización instala la aplicación en el perfil de Windows, también si se inicia desde una copia portátil. **Actualizar yt-dlp** actualiza únicamente el motor de descargas.

Cada envío a la rama main genera una versión de Windows en GitHub Actions y publica ambos ejecutables en Releases. Para enviar cambios en los archivos ya registrados desde PowerShell, usa `./publicar.ps1 -Mensaje "Descripción del cambio"`. Añade los archivos nuevos con git add antes de publicar. El proceso requiere acceso de escritura al repositorio.

Si el repositorio pasa a privado, **Comprobar actualizaciones** ofrece abrir GitHub en el navegador. Inicia sesión con una cuenta con acceso al proyecto. Desde la última versión descarga el instalador, cierra la aplicación y ejecútalo. La sesión permanece en el navegador.

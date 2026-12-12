import io
import struct
from pathlib import Path
from PIL import Image, ImageDraw

target = Path(__file__).parent / "yotube.ico"
sizes = [16, 24, 32, 48, 64, 128, 256]
images = []
for size in sizes:
    im = Image.new("RGBA", (256, 256))
    draw = ImageDraw.Draw(im)
    draw.rounded_rectangle((8, 8, 248, 248), radius=54, fill="#103368")
    draw.rounded_rectangle((26, 51, 230, 187), radius=32, fill="#2865d4")
    draw.polygon([(76, 80), (76, 156), (128, 118)], fill="#ffffff")
    draw.rounded_rectangle((155, 80, 175, 129), radius=9, fill="#b9f4f0")
    draw.polygon([(140, 123), (190, 123), (165, 153)], fill="#b9f4f0")
    draw.rounded_rectangle((90, 204, 166, 218), radius=7, fill="#b9f4f0")
    data = io.BytesIO()
    im.resize((size, size), Image.Resampling.LANCZOS).save(data, format="PNG")
    images.append(data.getvalue())
offset = 6 + 16 * len(sizes)
with target.open("wb") as stream:
    stream.write(struct.pack("<HHH", 0, 1, len(sizes)))
    for size, data in zip(sizes, images):
        stream.write(struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(data), offset))
        offset += len(data)
    for data in images:
        stream.write(data)

"""Render the existing DeltaTR mark as a multi-resolution Windows icon."""
from pathlib import Path
from PIL import Image, ImageDraw

root = Path(__file__).resolve().parents[1]
assets = root / 'src/DeltaTR.App/Assets'
scale = 4
image = Image.new('RGBA', (256 * scale, 256 * scale))
draw = ImageDraw.Draw(image)
draw.rounded_rectangle((8*scale, 8*scale, 248*scale-1, 248*scale-1), radius=52*scale,
                       fill='#252D2D', outline='#52605B', width=2*scale)

def polygon(points, color):
    draw.polygon([((38 + x*10)*scale, (63 + y*10)*scale) for x, y in points], fill=color)

# Same geometry as the application title bar, with the small delta in copper.
polygon([(0,13), (8,0), (12,0), (4,13)], '#F3F4EF')
polygon([(9,13), (14,5), (18,13)], '#D89A7B')
image = image.resize((256,256), Image.Resampling.LANCZOS)
image.save(assets / 'DeltaTR.png')
image.save(assets / 'DeltaTR.ico', sizes=[(n,n) for n in (16,20,24,32,40,48,64,128,256)])
print(assets / 'DeltaTR.ico')

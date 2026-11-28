"""Procedural symmetric soundwave animation for KS Pro's 780 x 248 screen.
Pillow renders original frames; native dashboard text stays live and separate.
"""
from pathlib import Path
import copy, hashlib, json, math, re, shutil
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageChops
from recording_halo import encode, screen_mask, write_halo

ROOT = Path(__file__).resolve().parents[2]
DEST = ROOT / 'src/DeltaTR.Hardware.Moza/Assets/DeltaTR KS Pro'
RES = DEST / 'Resource/MD5'
PREVIEW = ROOT / 'artifacts/moza-wave-design'
RES.mkdir(parents=True, exist_ok=True)
PREVIEW.mkdir(parents=True, exist_ok=True)
dashboard = DEST / 'DeltaTR KS Pro.mzdash'
old_resources = json.loads(dashboard.read_text(encoding='utf-8')).get('imageResources', []) if dashboard.exists() else []
doc = json.loads((Path(__file__).parent / 'VoiceTemplate.mzdash').read_text(encoding='utf-8-sig'))
doc['name'] = 'DeltaTR KS Pro Fullscreen Radio'
# Versioned identity avoids Pit House retaining the old dashboard's cached layout.
doc['window']['GUID'] = 'deltatr-ks-pro-ai-dialog-v13'
doc['lastModified'] = 1795824000
doc['imageResources'] = []
screen = doc['children'][0]
screen['name'] = doc['name']
base = copy.deepcopy(screen['children'][0])
screen['children'] = []
state = 'String(_result || "").split("|")[0]'
# The existing five fields carry state and the centered row's y coordinate.
# The style adds a 0, 1 or 2 pixel baseline offset (see WheelScreen.EncodeRows).
style_index = '((Number(String(_result || "").split("|")[1]) || 102) + 8) % 22'
ai_mode = f'({style_index}) === 2'

def binding(expr, row=0):
    return {'type': 'METHOD_CHAINING', 'methods': [f'Telemetry.get("v1/gameData/DeltaTRRadio{row + 1 if row else ""}").value', expr]}

def control(i, name, x, y, w, h):
    c = copy.deepcopy(base)
    c.update(id=i, name=name, binding={})
    c['general'].update(x=x, y=y, width=w, height=h, backgroundColor={'color': '#00000000', 'type': 'SOLID'})
    c['text'].update(fontFamily='Source Han Sans CN', wrapText=True,
                     horizontalAlignment='AlignCenter', verticalAlignment='AlignCenter',
                     paddingLeft=0, paddingRight=0, paddingTop=0, paddingBottom=0)
    return c

def waveform(frame):
    # A single symmetric meter spans the screen; no empty lane at the center.
    phase = math.tau * frame / 48
    width, height = WAVE_BOX[2] - WAVE_BOX[0], WAVE_BOX[3] - WAVE_BOX[1]
    layer = Image.new('RGB', (width, height))
    draw = ImageDraw.Draw(layer)
    draw.line((2, height//2-1, width-3, height//2-1), fill=(68, 53, 40))
    draw.line((2, height//2, width-3, height//2), fill=(68, 53, 40))
    for column in range(83):
        distance = abs(column - 41) / 41
        envelope = .22 + .78 * math.cos(math.pi * distance / 2) ** .9
        motion = .58 + .24 * math.cos(phase - 6*distance) + .18 * math.sin(2*phase + 7*distance)
        peak = 1.6 + envelope * (4 + 6.2 * motion)
        x = 2 + 9 * column
        for level in range(13):
            coverage = min(1., max(0., peak - level))
            if not coverage:
                break
            crest = (level / peak) ** 1.8
            color = tuple(round(coverage * (low + (high-low)*crest))
                          for low, high in zip((141, 91, 56), (255, 230, 193)))
            for y in (height//2 - 3 - level*5, height//2 + level*5):
                draw.rectangle((x, y, x+5, y+2), fill=color)
        marker = round((peak + 1.3 + .6 * math.cos(phase - 8*distance)) * 5)
        for y in (height//2 - marker - 1, height//2 + marker):
            draw.line((x, y, x+5, y), fill=(211, 187, 153))
    return layer

def animation(name, frames):
    # A fixed palette keeps unchanged pixels identical across frames. Disposal 1
    # retains the previous frame; the encoder only stores changed rectangles.
    thumbnail = Image.new('RGB', (frames[0].width, frames[0].height * 6))
    for i, frame in enumerate(frames[::8]):
        thumbnail.paste(frame, (0, i * frame.height))
    palette = thumbnail.quantize(colors=64)
    indexed = [frame.quantize(palette=palette, dither=Image.Dither.NONE) for frame in frames]
    path = PREVIEW / (name + '.gif')
    indexed[0].save(path, save_all=True, append_images=indexed[1:], duration=60,
                    loop=0, disposal=1, optimize=True, palette=palette.getpalette())
    return path

def ai_waveform(frame):
    # Continuous silk ribbons: different geometry as well as color from telemetry.
    width, height = 748, 152
    layer = Image.new('RGB', (width*2, height*2))
    ink = ImageDraw.Draw(layer)
    phase = math.tau * frame / 48
    for line, color in enumerate([(154, 139, 196), (204, 197, 229), (147, 170, 198)]):
        points = []
        for x in range(width):
            t = x / (width - 1)
            envelope = math.sin(math.pi*t) ** .7
            y = height/2 + envelope * (24*math.sin(t*math.tau*1.4-phase+line*1.8) + 9*math.sin(t*math.tau*2+phase))
            points.append((x*2, y*2))
        ink.line(points, fill=color, width=4)
    glow = layer.filter(ImageFilter.GaussianBlur(16))
    return ImageChops.add(layer, glow.point(lambda value: min(255, value*3))).resize((width, height), Image.Resampling.LANCZOS)

def image_control(i, name, file, box, visible=True):
    data = file.read_bytes()
    path = RES / (hashlib.md5(data).hexdigest() + file.suffix)
    path.write_bytes(data)
    src = 'MD5/' + path.name
    doc['imageResources'].append(src)
    x, y, right, bottom = box
    item = control(i, name, x, y, right-x, bottom-y)
    item['general']['visible'] = visible
    item.pop('text', None); item.pop('textEffect', None)
    item.update(type='Image.qml', image={'src': src})
    screen['children'].append(item)
    return item

WAVE_BOX = (16, 48, 764, 200)
wave = animation('wave-studio', [waveform(n) for n in range(48)])
poster = PREVIEW / 'wave-first-studio.png'
with Image.open(wave) as encoded:
    encoded.convert('RGB').save(poster)
# Keep both background layers mounted through all speech states.
image_control(2101, 'Wave first frame', poster, WAVE_BOX)
image_control(2102, 'Continuous wave', wave, WAVE_BOX)
ai_wave = animation('wave-ai', [ai_waveform(n) for n in range(48)])
ai_poster = PREVIEW / 'wave-first-ai.png'
with Image.open(ai_wave) as encoded:
    encoded.convert('RGB').save(ai_poster)
for ident, name, path in [(2111, 'AI first frame', ai_poster), (2112, 'AI silk wave', ai_wave)]:
    item = image_control(ident, name, path, WAVE_BOX, False)
    item['binding']['general.visible'] = binding(ai_mode)
halo = PREVIEW / 'recording-halo-studio.gif'
write_halo(halo, None, (352, 112))
ai_halo = PREVIEW / 'recording-halo-ai.gif'
write_halo(ai_halo, [(149, 132, 187), (182, 168, 212), (219, 212, 233), (178, 194, 215), (201, 188, 224)])
paths = {'studio': (wave, halo), 'ai': (ai_wave, ai_halo)}

# Input and output share the same shade and live text.
shade = control(2103, 'Text contrast', 16, 48, 748, 152)
shade['text']['text'] = ''
shade['general'].update(visible=False, backgroundColor={'type': 'SOLID', 'color': '#CA000000'})
shade['binding']['general.visible'] = binding(f'["listen","think","reply","offline"].includes({state})')
screen['children'].append(shade)

ring = image_control(2100, 'Recording halo', halo, (0, 0, 780, 248), False)
ring['binding']['general.visible'] = binding(f'{state} === "listen" && !({ai_mode})')
ai_ring = image_control(2110, 'AI recording halo', ai_halo, (0, 0, 780, 248), False)
ai_ring['binding']['general.visible'] = binding(f'{state} === "listen" && ({ai_mode})')

# Each row is sent independently to fit the firmware's UTF-8 field limit.
# State and physical y coordinate precede the text; pipes in a driver's reply survive.
for row in range(5):
    text = control(2201 + row, f'Radio line {row+1}', 12, 102, 756, 44)
    text['text'].update(text='', fontSize=30, fontWeight=500, wrapText=False,
                        fontColor={'color': '#FFF6F1E8', 'type': 'SOLID'})
    text['binding']['text.text'] = binding('String(_result || "").split("|").slice(2).join("|")', row)
    text['binding']['general.y'] = binding(f'(Number(String(_result || "").split("|")[1]) || 102) - ({style_index})', row)
    screen['children'].append(text)

mask = screen_mask()
mask_file = PREVIEW / 'screen-corners.png'
mask.save(mask_file)
image_control(2300, 'Rounded screen corners', mask_file, (0, 0, 780, 248))
dashboard.write_text(json.dumps(doc, ensure_ascii=False, indent=2), encoding='utf-8')

# Remove only obsolete generated hashes named by the previous project dashboard.
for name in old_resources:
    if re.fullmatch(r'MD5/[0-9a-f]{32}\.(gif|png)', name) and name not in doc['imageResources']:
        path = RES / Path(name).name
        if path.is_file():
            try: path.unlink()
            except PermissionError: print('Unused resource is open in the editor; retained:', path.name)

def preview_frame(meter, edge, tick, edge_tick, mode, lines, font):
    preview = Image.new('RGB', (780, 248))
    meter.seek(tick % meter.n_frames)
    tile = meter.convert('RGB').resize((WAVE_BOX[2]-WAVE_BOX[0], WAVE_BOX[3]-WAVE_BOX[1]),
                                       Image.Resampling.BILINEAR)
    if mode != 'idle':
        tile = Image.blend(tile, Image.new('RGB', tile.size), 202/255)
    preview.paste(tile, WAVE_BOX)
    if mode == 'listen':
        edge.seek(edge_tick % edge.n_frames)
        light = edge.convert('RGBA').resize(preview.size, Image.Resampling.BILINEAR)
        preview.paste(light, mask=light.getchannel('A'))
    draw = ImageDraw.Draw(preview)
    for n, line in enumerate(lines):
        draw.text((390, 124 + (n - (len(lines)-1)/2)*44), line, font=font, anchor='mm', fill='#f6f1e8')
    preview.paste(mask, mask=mask.getchannel('A'))
    return preview

web_assets = ROOT / 'src/DeltaTR.App/Web/assets'
web_assets.mkdir(parents=True, exist_ok=True)
font = ImageFont.truetype('C:/Windows/Fonts/msyh.ttc', 30)
for style, (wave, halo) in paths.items():
    with Image.open(wave) as meter, Image.open(halo) as edge:
        for mode, lines in [('idle', []), ('listen', ['我应该第几圈进站？' if style == 'ai' else '工程师，我应该第几圈进站？']),
                            ('reply', ['你目前第三，落后前车一点二秒。', '保持当前节奏。'])]:
            preview = preview_frame(meter, edge, 12, 6, mode, lines, font)
            preview.save(PREVIEW / (style + '-' + mode + '.png'))
        shutil.copyfile(PREVIEW / (style + '-listen.png'), web_assets / ('ks-pro-wave.png' if style == 'studio' else f'ks-pro-{style}.png'))

        # Eight-second UI preview. The edge begins its loop when recording starts.
        timeline = [
            (36, 'idle', []), (8, 'listen', ['请讲话']), (9, 'listen', ['与前车']),
            (10, 'listen', ['与前车的差距']), (25, 'listen', ['与前车的差距是多少？']),
            (44, 'reply', ['落后前车 1.2 秒。']), (12, 'idle', []),
        ]
        if style == 'ai':
            timeline = [(36, 'idle', []), (8, 'listen', ['请讲话']), (9, 'listen', ['我应该']),
                        (10, 'listen', ['我应该第几圈']), (25, 'listen', ['我应该第几圈进站？']),
                        (44, 'reply', ['还需要每圈油耗，才能建议进站圈数。']), (12, 'idle', [])]
        frames = []
        edge_tick = 0
        for ticks, mode, lines in timeline:
            for _ in range(ticks):
                frames.append(preview_frame(meter, edge, len(frames), edge_tick//2, mode, lines, font))
                if mode == 'listen':
                    edge_tick += 1
        encode(frames, web_assets / ('ks-pro-radio.gif' if style == 'studio' else f'ks-pro-{style}.gif'), 256, 60)
print(dashboard)

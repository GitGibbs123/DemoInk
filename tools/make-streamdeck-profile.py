"""Builds DemoInk.streamDeckProfile for a 15-key Stream Deck (MK.2) from the hotkeys in DemoInk.ini.
Run from the project folder:  python tools/make-streamdeck-profile.py
Double-click the result to import it into the Stream Deck app. Re-run it after changing hotkeys.

Layout (5 across, 3 down). Top level: one DemoInk folder button.
  DemoInk folder:  Back  Draw    Arrow  Line   Rectangle
                   Red   Green   Blue   Yellow Orange
                   Eraser Undo   Highlight Clear  More >
  More folder:     Back  Ellipse Text   Whiteboard Blackboard
                   .     Pink    White  Black  .
                   .     Cursor  Timer  .      .
"""
import json, os, uuid, zipfile
from PIL import Image, ImageDraw, ImageFont

root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
icons = os.path.join(root, 'StreamDeck-icons')
ini = os.path.join(os.environ.get('APPDATA', ''), 'DemoInk', 'DemoInk.ini')
if not os.path.exists(ini):
    ini = os.path.join(root, 'DemoInk.ini')

cfg = {}
if os.path.exists(ini):
    for line in open(ini, encoding='utf-8', errors='replace'):
        line = line.strip()
        if line and line[0] not in '#;' and '=' in line:
            k, v = line.split('=', 1)
            cfg[k.strip().lower()] = v.strip()

def get(name, default):
    return cfg.get(name.lower(), default)

def hotkey(text):
    mods, key = 0, None
    flags = dict(Ctrl=False, Alt=False, Shift=False, Win=False)
    for part in text.split('+'):
        p = part.strip().lower()
        if p in ('ctrl', 'control'): flags['Ctrl'] = True; mods |= 2
        elif p == 'alt': flags['Alt'] = True; mods |= 4
        elif p == 'shift': flags['Shift'] = True; mods |= 1
        elif p == 'win': flags['Win'] = True; mods |= 8
        else: key = p
    if key is None or len(key) != 1 or not key.isalnum():
        raise ValueError('Unsupported hotkey for the profile generator: ' + text)
    vk = ord(key.upper())
    entry = {"KeyCmd": flags['Win'], "KeyCtrl": flags['Ctrl'], "KeyModifiers": mods, "KeyOption": flags['Alt'],
             "KeyShift": flags['Shift'], "NativeCode": vk, "QTKeyCode": vk, "VKeyCode": vk}
    empty = {"KeyCmd": False, "KeyCtrl": False, "KeyModifiers": 0, "KeyOption": False, "KeyShift": False,
             "NativeCode": 146, "QTKeyCode": 33554431, "VKeyCode": -1}
    return {"Coalesce": True, "Hotkeys": [entry, empty, empty, empty]}

# ---------- icons we draw ourselves (no text on any icon; names go in the Title field) ----------
BG = Image.open(os.path.join(icons, '01-draw.png')).convert('RGBA').getpixel((72, 12))

def tile():
    im = Image.new('RGBA', (144, 144), (0, 0, 0, 0))
    ImageDraw.Draw(im).rounded_rectangle((0, 0, 143, 143), radius=28, fill=BG)
    return im

def make_app_icon(path):
    # The app's own icon (it already has the rounded dark tile), at the button size.
    Image.open(os.path.join(root, 'DemoInk.ico')).convert('RGBA').resize((144, 144), Image.LANCZOS).save(path)

def make_more_icon(path):
    im = tile(); d = ImageDraw.Draw(im)
    for x in (38, 72, 106):
        d.ellipse((x - 9, 63, x + 9, 81), fill=(255, 255, 255, 255))
    im.save(path)

def make_undo_icon(path):
    # Counter-clockwise ring arrow: a clockwise one (gap top right, head at the top) mirrored left to right.
    import math
    S = 4
    big = Image.new('RGBA', (144 * S, 144 * S), (0, 0, 0, 0))
    d = ImageDraw.Draw(big)
    d.rounded_rectangle((0, 0, 144 * S - 1, 144 * S - 1), radius=28 * S, fill=BG)
    cx, cy, r, w = 72 * S, 76 * S, 34 * S, 11 * S
    d.arc((cx - r, cy - r, cx + r, cy + r), start=10, end=280, fill=(255, 255, 255, 255), width=w)
    th = math.radians(280)
    px, py = cx + r * math.cos(th), cy + r * math.sin(th)           # end of the arc
    tx, ty = -math.sin(th), math.cos(th)                             # direction of travel (clockwise)
    nx, ny = -ty, tx
    hl, hw = 24 * S, 20 * S
    bx, by = px - tx * 2 * S, py - ty * 2 * S
    d.polygon([(bx + nx * hw, by + ny * hw), (bx - nx * hw, by - ny * hw), (bx + tx * hl, by + ty * hl)], fill=(255, 255, 255, 255))
    big = big.resize((144, 144), Image.LANCZOS).transpose(Image.FLIP_LEFT_RIGHT)
    big.save(path)

# ---------- actions ----------
def new_id(): return str(uuid.uuid4())

def title_state(image, title, size=12):
    return {"FontFamily": "", "FontSize": size, "FontStyle": "", "FontUnderline": False, "Image": "Images/" + image,
            "OutlineThickness": 2, "ShowTitle": True, "Title": title, "TitleAlignment": "bottom", "TitleColor": "#ffffff"}

def action(title, hk_text, image, size=12):
    return {"ActionID": new_id(), "LinkedTitle": True, "Name": "Hotkey",
            "Plugin": {"Name": "Activate a Key Command", "UUID": "com.elgato.streamdeck.system.hotkey", "Version": "1.0"},
            "Resources": None, "Settings": hotkey(hk_text), "State": 0,
            "States": [title_state(image, title, size)], "UUID": "com.elgato.streamdeck.system.hotkey"}

def folder(title, child_uuid, image):
    return {"ActionID": new_id(), "LinkedTitle": True, "Name": "Create Folder",
            "Plugin": {"Name": "Create Folder", "UUID": "com.elgato.streamdeck.profile.openchild", "Version": "1.0"},
            "Resources": None, "Settings": {"ProfileUUID": child_uuid}, "State": 0,
            "States": [title_state(image, title)], "UUID": "com.elgato.streamdeck.profile.openchild"}

def back():
    return {"ActionID": new_id(), "LinkedTitle": True, "Name": "Parent Folder", "Resources": None, "Settings": {},
            "State": 0, "States": [{}], "UUID": "com.elgato.streamdeck.profile.backtoparent"}

def page_manifest(actions):
    return {"Controllers": [{"Actions": actions, "Type": "Keypad"}], "Icon": "", "Name": ""}

def icon_for(prefix):
    return [f for f in os.listdir(icons) if f.startswith(prefix)][0]

# (title, hotkey text, icon file, title size)
G = lambda n, d: get('Hotkey.' + n, d)
CH = lambda k, d: get('ColorHotkey.' + k, d)
A = {
    'Draw': ('Draw', G('Draw', 'Ctrl+Alt+S'), icon_for('01-'), 12),
    'Arrow': ('Arrow', G('Arrow', 'Ctrl+Alt+A'), icon_for('02-'), 12),
    'Line': ('Line', G('Line', 'Ctrl+Alt+Q'), icon_for('03-'), 12),
    'Rectangle': ('Rectangle', G('Rectangle', 'Ctrl+Alt+R'), icon_for('04-'), 11),
    'Ellipse': ('Ellipse', G('Ellipse', 'Ctrl+Alt+E'), icon_for('05-'), 12),
    'Eraser': ('Eraser', G('Eraser', 'Ctrl+Alt+D'), icon_for('06-'), 12),
    'Text': ('Text', G('Text', 'Ctrl+Alt+T'), icon_for('07-'), 12),
    'Whiteboard': ('Whiteboard', G('Whiteboard', 'Ctrl+Alt+W'), icon_for('08-'), 10),
    'Blackboard': ('Blackboard', G('Blackboard', 'Ctrl+Alt+K'), icon_for('09-'), 10),
    'Clear': ('Clear all', G('Clear', 'Ctrl+Alt+C'), icon_for('10-'), 12),
    'Undo': ('Undo', 'Ctrl+Z', '11-undo.png', 12),
    'Highlight': ('Highlight', get('DrawKey.Highlighter', 'H'), icon_for('12-'), 12),
    'Cursor': ('Cursor', G('Highlight', 'Ctrl+Alt+H'), icon_for('13-'), 12),
    'Timer': ('Timer', G('Timer', 'Ctrl+Alt+B'), icon_for('14-'), 12),
    'Red': ('Red', CH('R', 'Ctrl+Alt+1'), icon_for('20-'), 12),
    'Green': ('Green', CH('G', 'Ctrl+Alt+2'), icon_for('21-'), 12),
    'Blue': ('Blue', CH('B', 'Ctrl+Alt+3'), icon_for('22-'), 12),
    'Yellow': ('Yellow', CH('Y', 'Ctrl+Alt+4'), icon_for('23-'), 12),
    'Orange': ('Orange', CH('O', 'Ctrl+Alt+5'), icon_for('24-'), 12),
    'Pink': ('Pink', CH('P', 'Ctrl+Alt+6'), icon_for('25-'), 12),
    'White': ('White', CH('1', 'Ctrl+Alt+7'), icon_for('26-'), 12),
    'Black': ('Black', CH('0', 'Ctrl+Alt+8'), icon_for('27-'), 12),
}

# layouts: (col,row) -> name, 'BACK' or 'MORE'
main_layout = {
    (0, 0): 'BACK', (1, 0): 'Draw', (2, 0): 'Arrow', (3, 0): 'Line', (4, 0): 'Rectangle',
    (0, 1): 'Red', (1, 1): 'Green', (2, 1): 'Blue', (3, 1): 'Yellow', (4, 1): 'Orange',
    (0, 2): 'Eraser', (1, 2): 'Undo', (2, 2): 'Highlight', (3, 2): 'Clear', (4, 2): 'MORE',
}
more_layout = {
    (0, 0): 'BACK', (1, 0): 'Ellipse', (2, 0): 'Text', (3, 0): 'Whiteboard', (4, 0): 'Blackboard',
    (1, 1): 'Pink', (2, 1): 'White', (3, 1): 'Black',
    (1, 2): 'Cursor', (2, 2): 'Timer',
}

top_id, main_id, more_id, default_id = (str(uuid.uuid4()) for _ in range(4))
profile_id = str(uuid.uuid4()).upper()
base = profile_id + '.sdProfile/'
out = os.path.join(root, 'DemoInk.streamDeckProfile')
tools_dir = os.path.join(root, 'tools')
generated = {'_app.png': os.path.join(tools_dir, '_app.png'), '_more.png': os.path.join(tools_dir, '_more.png'),
             '11-undo.png': os.path.join(tools_dir, '_undo.png')}
make_app_icon(generated['_app.png']); make_more_icon(generated['_more.png']); make_undo_icon(generated['11-undo.png'])

def build(layout, more_target=None):
    actions, images = {}, set()
    for (c, r), name in layout.items():
        key = '%d,%d' % (c, r)
        if name == 'BACK': actions[key] = back()
        elif name == 'MORE':
            actions[key] = folder('More', more_target, '_more.png'); images.add('_more.png')
        else:
            title, hk, img, size = A[name]
            actions[key] = action(title, hk, img, size); images.add(img)
    return actions, images

top_actions = {'0,0': folder('DemoInk', main_id, '_app.png')}
main_actions, main_images = build(main_layout, more_id)
more_actions, more_images = build(more_layout)
manifest = {"Device": {"Model": "20GBA9901", "UUID": ""}, "Name": "DemoInk",
            "Pages": {"Current": top_id, "Default": default_id, "Pages": [top_id]}, "Version": "3.0"}

def put(z, folder_id, actions, images):
    d = base + 'Profiles/' + folder_id.upper() + '/'
    z.writestr(d + 'manifest.json', json.dumps(page_manifest(actions), separators=(',', ':')))
    for img in images:
        src = generated.get(img) or os.path.join(icons, img)
        z.write(src, d + 'Images/' + img)

with zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED) as z:
    z.writestr(base + 'manifest.json', json.dumps(manifest, separators=(',', ':')))
    z.writestr(base + 'Profiles/' + default_id.upper() + '/manifest.json', json.dumps(page_manifest(None), separators=(',', ':')))
    put(z, top_id, top_actions, {'_app.png'})
    put(z, main_id, main_actions, main_images)
    put(z, more_id, more_actions, more_images)
for p in list(generated.values()):
    if os.path.exists(p): os.remove(p)

print('Wrote', out)
for label, layout in (('DemoInk folder', main_layout), ('More folder', more_layout)):
    print(label)
    for r in range(3):
        print('  ' + ' | '.join((A[layout[(c, r)]][0] if layout.get((c, r)) in A else (layout.get((c, r)) or '-')).ljust(10) for c in range(5)))

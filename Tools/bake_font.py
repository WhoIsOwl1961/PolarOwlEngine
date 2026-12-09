"""
Запекает шрифт TTF/OTF в атлас для движка: <имя>.png (белые буквы с прозрачностью) + <имя>.json (где какая буква).

Использование:
    python bake_font.py <шрифт.ttf> <размер_в_пикселях> <имя_результата>
Пример:
    python bake_font.py C:\\Windows\\Fonts\\arial.ttf 32 Sandbox\\Assets\\Fonts\\arial32

Нужен Python 3 и Pillow:  pip install pillow
В игре:  var font = Content.LoadFont("Fonts/arial32.json");

Набор символов: ASCII, кириллица (А–я, Ё, ё) и типографские знаки — см. CHARSET ниже.
Проверь лицензию шрифта, прежде чем класть его в игру: не все шрифты можно распространять.
"""
import json
import os
import sys

from PIL import Image, ImageDraw, ImageFont

CHARSET = (
    [chr(c) for c in range(32, 127)]
    + [chr(c) for c in range(0x410, 0x450)]
    + ["Ё", "ё", "«", "»", "—", "–", "…", "№", "×", "°", "•", "←", "↑", "→", "↓"]
)

PADDING = 2       # пустые пиксели вокруг буквы, чтобы соседние не «просвечивали»
ATLAS_WIDTH = 512


def bake(font_path: str, size: int, out_base: str) -> None:
    font = ImageFont.truetype(font_path, size)
    ascent, descent = font.getmetrics()
    line_height = ascent + descent + max(1, size // 8)

    glyphs = []
    for ch in CHARSET:
        left, top, right, bottom = font.getbbox(ch, anchor="ls")
        glyphs.append({
            "char": ch,
            "w": max(0, right - left),
            "h": max(0, bottom - top),
            "left": left,
            "top": top,
            "adv": round(font.getlength(ch)),
        })

    # Раскладываем буквы по полкам слева направо, сверху вниз.
    x = y = PADDING
    shelf_height = 0
    for g in glyphs:
        if g["w"] == 0 or g["h"] == 0:
            g["x"] = g["y"] = 0
            continue
        if x + g["w"] + PADDING > ATLAS_WIDTH:
            x = PADDING
            y += shelf_height + PADDING
            shelf_height = 0
        g["x"], g["y"] = x, y
        x += g["w"] + PADDING
        shelf_height = max(shelf_height, g["h"])
    height = y + shelf_height + PADDING
    height = (height + 3) // 4 * 4

    alpha = Image.new("L", (ATLAS_WIDTH, height), 0)
    draw = ImageDraw.Draw(alpha)
    for g in glyphs:
        if g["w"] == 0 or g["h"] == 0:
            continue
        draw.text((g["x"] - g["left"], g["y"] - g["top"]), g["char"], font=font, fill=255, anchor="ls")

    atlas = Image.new("RGBA", (ATLAS_WIDTH, height), (255, 255, 255, 0))
    atlas.putalpha(alpha)

    out_dir = os.path.dirname(out_base)
    if out_dir:
        os.makedirs(out_dir, exist_ok=True)
    png_name = os.path.basename(out_base) + ".png"
    atlas.save(out_base + ".png", optimize=True)

    data = {
        "texture": png_name,
        "size": size,
        "lineHeight": line_height,
        "base": ascent,
        "width": ATLAS_WIDTH,
        "height": height,
        "glyphs": [
            {
                "c": ord(g["char"]),
                "x": g["x"], "y": g["y"], "w": g["w"], "h": g["h"],
                # смещение картинки буквы от верхнего левого угла строки
                "ox": g["left"], "oy": ascent + g["top"],
                "adv": g["adv"],
            }
            for g in glyphs
        ],
    }
    with open(out_base + ".json", "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, separators=(",", ":"))
    print(f"{out_base}.png ({ATLAS_WIDTH}x{height}) и {out_base}.json: {len(glyphs)} символов")


if __name__ == "__main__":
    if len(sys.argv) != 4:
        print(__doc__)
        sys.exit(1)
    bake(sys.argv[1], int(sys.argv[2]), sys.argv[3])

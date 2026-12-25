"""Génère les images des installateurs .msi (RaxoShare.Setup/Paquets/Images) et l'icône du launcher. Usage : python RaxoShare.Setup/Outils/images.py"""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

RACINE = Path(__file__).parent.parent.parent
ASSETS = RACINE / "RaxoShare.LauncherClient/Windows/Assets"
OUT = RACINE / "RaxoShare.Setup/Paquets/Images"
BG = "#3a2434"
ACC = "#ff7d55"
INK = "#fff8f1"
K = 4  # dessin agrandi puis réduit, pour des bords nets


def logo(d, x, y, s, hole):
    """Le « R » de icone.svg : hampe, boucle, jambe, point. s = taille d'une unité."""
    p = lambda a, b: (x + (a - 18) * s, y + (b - 14) * s)
    d.rectangle([p(18, 14), p(28, 50)], fill=ACC)
    d.rectangle([p(28, 14), p(34, 38)], fill=ACC)
    d.ellipse([p(22, 14), p(46, 38)], fill=ACC)
    d.polygon([p(28, 37.8), p(38, 37), p(47, 50), p(36, 50), p(28, 38)], fill=ACC)
    d.ellipse([p(28, 22), p(36, 30)], fill=hole)


def font(size):
    return ImageFont.truetype(str(ASSETS / "Fredoka-SemiBold.ttf"), size)


def dialog():
    im = Image.new("RGB", (493 * K, 312 * K), "white")
    d = ImageDraw.Draw(im)
    side = Image.new("RGB", (164 * K, 312 * K), BG)
    s = ImageDraw.Draw(side)

    for i in range(5):  # les boucles du fond d'écran de l'app
        r = (46 + i * 34) * K
        c = 0x40 - i * 9
        s.ellipse([164 * K - r, -r, 164 * K + r, r], outline=(58 + c, 36 + c // 3, 52 + c // 2), width=13 * K)

    logo(s, 24 * K, 176 * K, 1.5 * K, BG)
    s.text((23 * K, 246 * K), "RaxoShare", font=font(25 * K), fill=INK)
    im.paste(side, (0, 0))
    return im.resize((493, 312), Image.LANCZOS)


def banner():
    im = Image.new("RGB", (493 * K, 58 * K), "white")
    d = ImageDraw.Draw(im)
    d.rectangle([435 * K, 0, 493 * K, 58 * K], fill=BG)
    logo(d, 450 * K, 11 * K, 1 * K, BG)
    return im.resize((493, 58), Image.LANCZOS)


def icon():
    im = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    d.rounded_rectangle([0, 0, 1023, 1023], 270, fill="#5a2740")
    logo(d, 1024 * .29, 1024 * .19, 17.6, "#5a2740")
    return im


icon().save(ASSETS / "raxo.ico", sizes=[(n, n) for n in (16, 24, 32, 48, 64, 128, 256)])
dialog().save(OUT / "dialogue.bmp")
banner().save(OUT / "bandeau.bmp")

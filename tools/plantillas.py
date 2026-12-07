"""Corta las plantillas que declara pack.toml desde sus capturas.

Las plantillas son arte del juego y no se suben al repo: este script las regenera.

Uso: pip install opencv-python-headless numpy
     python tools/plantillas.py [packs/limbus]
"""
import sys
import tomllib
from pathlib import Path

import cv2
import numpy as np


def main():
    pack = Path(sys.argv[1] if len(sys.argv) > 1 else Path(__file__).resolve().parents[1] / "packs" / "limbus")
    config = tomllib.loads((pack / "pack.toml").read_text(encoding="utf-8"))
    salida = pack / "templates"
    salida.mkdir(exist_ok=True)
    ancho, alto = config["juego"]["ancho"], config["juego"]["alto"]

    for pantalla in config["pantalla"]:
        for p in pantalla["plantilla"]:
            # imdecode: cv2.imread falla en Windows con rutas que tengan tildes.
            img = cv2.imdecode(np.fromfile(pack / "capturas" / p["captura"], np.uint8), cv2.IMREAD_COLOR)
            if img.shape[1] != ancho or img.shape[0] != alto:
                sys.exit(f"{p['captura']} mide {img.shape[1]}x{img.shape[0]}, el pack espera {ancho}x{alto}")
            x, y, w, h = p["recorte"]
            recorte = img[y:y + h, x:x + w]
            cv2.imencode(".png", recorte)[1].tofile(salida / f"{p['nombre']}.png")
            print(f"{pantalla['nombre']:10} {p['nombre']:20} {w}x{h} desde {p['captura']}")


if __name__ == "__main__":
    main()

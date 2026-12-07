"""Prueba de referencia que el comparador de Rust debe igualar (12 de 13).

Uso: pip install opencv-python-headless numpy
     python tools/referencia/clasificar_nodos.py
"""
from pathlib import Path

import cv2
import numpy as np

CAPTURAS = Path(__file__).resolve().parents[2] / "packs" / "limbus" / "capturas"

# Zona útil de cada icono, en fracciones: x0, y0, x1, y1.
RECORTES = {
    "normal": (.27, .27, .73, .56),
    "mediano": (.38, .31, .62, .60),
    "dificil": (.30, .30, .72, .62),
    "jefe_opcional": (.38, .28, .64, .66),
    "trivia": (.32, .22, .64, .80),
    "tienda": (.26, .20, .76, .62),
    "jefe_final": (.26, .22, .70, .56),
}

# Centro de cada nodo en mapa.png (1575x833), ubicado a mano.
NODOS = {
    (536, 258): "normal", (695, 390): "normal", (855, 258): "normal",
    (855, 390): "normal", (536, 390): "trivia", (1015, 390): "trivia",
    (855, 523): "trivia", (536, 523): "mediano", (1015, 523): "mediano",
    (695, 256): "dificil", (1015, 256): "jefe_opcional",
    (1175, 390): "tienda", (1338, 390): "jefe_final",
}


def leer(nombre):
    # imdecode: cv2.imread falla en Windows con rutas que tengan tildes.
    datos = np.fromfile(CAPTURAS / f"{nombre}.png", np.uint8)
    return cv2.imdecode(datos, cv2.IMREAD_COLOR).max(axis=2)


def plantilla(nombre):
    img = leer(f"nodo_{nombre}")
    h, w = img.shape
    x0, y0, x1, y1 = RECORTES[nombre]
    return img[int(y0 * h):int(y1 * h), int(x0 * w):int(x1 * w)]


def puntaje(celda, icono):
    mejor = 0.0
    for ancho in range(24, 60, 2):
        s = ancho / icono.shape[1]
        k = cv2.resize(icono, None, fx=s, fy=s, interpolation=cv2.INTER_AREA)
        if k.shape[0] < celda.shape[0] and k.shape[1] < celda.shape[1]:
            r = cv2.matchTemplate(celda, k, cv2.TM_CCOEFF_NORMED)
            mejor = max(mejor, float(r.max()))
    return mejor


def main():
    mapa = leer("mapa")
    iconos = {n: plantilla(n) for n in RECORTES}
    aciertos = 0
    for (x, y), real in NODOS.items():
        celda = mapa[y - 45:y + 40, x - 45:x + 45]
        celda = cv2.normalize(celda, None, 0, 255, cv2.NORM_MINMAX)
        orden = sorted(((puntaje(celda, i), n) for n, i in iconos.items()), reverse=True)
        (p1, n1), (p2, n2) = orden[:2]
        ok = n1 == real
        aciertos += ok
        print(f"{'OK ' if ok else 'MAL'} {real:14} -> {n1:14} {p1:.2f}  2a: {n2} {p2:.2f}  ventaja {p1 - p2:.2f}")
    print(f"\n{aciertos} de {len(NODOS)}")


if __name__ == "__main__":
    main()

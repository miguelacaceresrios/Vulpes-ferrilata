//! Datos y criterio de tools/referencia/clasificar_nodos.py, compartidos por las pruebas.

use std::path::PathBuf;

use vulpes_vision::imagen::Gris;

pub const RECORTES: [(&str, [f64; 4]); 7] = [
    ("normal", [0.27, 0.27, 0.73, 0.56]),
    ("mediano", [0.38, 0.31, 0.62, 0.60]),
    ("dificil", [0.30, 0.30, 0.72, 0.62]),
    ("jefe_opcional", [0.38, 0.28, 0.64, 0.66]),
    ("trivia", [0.32, 0.22, 0.64, 0.80]),
    ("tienda", [0.26, 0.20, 0.76, 0.62]),
    ("jefe_final", [0.26, 0.22, 0.70, 0.56]),
];

// Centro de cada nodo en mapa.png (1575x833), ubicado a mano.
pub const NODOS: [((usize, usize), &str); 13] = [
    ((536, 258), "normal"),
    ((695, 390), "normal"),
    ((855, 258), "normal"),
    ((855, 390), "normal"),
    ((536, 390), "trivia"),
    ((1015, 390), "trivia"),
    ((855, 523), "trivia"),
    ((536, 523), "mediano"),
    ((1015, 523), "mediano"),
    ((695, 256), "dificil"),
    ((1015, 256), "jefe_opcional"),
    ((1175, 390), "tienda"),
    ((1338, 390), "jefe_final"),
];

/// Celda alrededor de un nodo: x, y, ancho, alto (90×85, como la referencia).
pub fn celda((x, y): (usize, usize)) -> (usize, usize, usize, usize) {
    (x - 45, y - 45, 90, 85)
}

pub fn capturas() -> PathBuf {
    PathBuf::from(env!("CARGO_MANIFEST_DIR")).join("../../packs/limbus/capturas")
}

/// Los 7 iconos recortados a su zona útil.
pub fn iconos() -> Vec<(&'static str, Gris)> {
    RECORTES
        .iter()
        .map(|&(n, [x0, y0, x1, y1])| {
            let img = Gris::cargar_png(&capturas().join(format!("nodo_{n}.png"))).unwrap();
            (n, img.recorte_relativo(x0, y0, x1, y1))
        })
        .collect()
}

/// Corre `clasificar` sobre cada nodo (debe devolver puntajes de mayor a menor) y exige el criterio de la
/// fase 1: los mismos 12 aciertos que la referencia y ventaja mínima de 0.10 en cada uno.
pub fn exigir_criterio(mut clasificar: impl FnMut((usize, usize)) -> Vec<(f32, String)>) {
    let mut aciertos = 0;
    let mut ventaja_minima = f32::INFINITY;
    // jefe_final se resuelve por posición; cualquier otro fallo es una regresión.
    let mut fallos_inesperados = Vec::new();
    for (centro, real) in NODOS {
        let orden = clasificar(centro);
        let ((p1, n1), (p2, n2)) = (&orden[0], &orden[1]);
        let ok = n1 == real;
        if ok {
            aciertos += 1;
            ventaja_minima = ventaja_minima.min(p1 - p2);
        } else if real != "jefe_final" {
            fallos_inesperados.push(real);
        }
        println!(
            "{} {real:14} -> {n1:14} {p1:.4}  2a: {n2:14} {p2:.4}  ventaja {:.4}",
            if ok { "OK " } else { "MAL" },
            p1 - p2
        );
    }
    println!("\n{aciertos} de {}, ventaja mínima en aciertos {ventaja_minima:.4}", NODOS.len());

    assert!(fallos_inesperados.is_empty(), "fallan nodos que la referencia acierta: {fallos_inesperados:?}");
    assert!(ventaja_minima >= 0.10, "ventaja mínima {ventaja_minima:.4} < 0.10");
}

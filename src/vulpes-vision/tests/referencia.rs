//! Reproduce tools/referencia/clasificar_nodos.py llamando al comparador directamente.

mod comun;

use vulpes_vision::comparar::Plantilla;
use vulpes_vision::imagen::Gris;

#[test]
fn clasifica_los_nodos_del_mapa() {
    let mapa = Gris::cargar_png(&comun::capturas().join("mapa.png")).unwrap();
    let mut plantillas: Vec<Plantilla> = comun::iconos().into_iter().map(|(n, i)| Plantilla::nueva(n, i)).collect();

    comun::exigir_criterio(|centro| {
        let (x, y, w, h) = comun::celda(centro);
        let celda = mapa.recorte(x, y, x + w, y + h).normalizar();
        let mut orden: Vec<(f32, String)> = plantillas
            .iter_mut()
            .map(|p| (p.mejor_escala(&celda, (24..60).step_by(2)).map_or(0.0, |c| c.puntaje), p.nombre.clone()))
            .collect();
        orden.sort_by(|a, b| b.0.total_cmp(&a.0));
        orden
    });
}

use std::path::{Path, PathBuf};

use crate::comparar::{Coincidencia, Plantilla};
use crate::imagen::Cuadro;

/// De dónde salen los cuadros. Por ahora solo una carpeta de PNG; la ventana del juego llega en la fase 2.
pub struct Fuente {
    archivos: Vec<PathBuf>,
    siguiente: usize,
    cuadro: Option<Cuadro>,
    plantillas: Vec<Plantilla>,
}

/// Mejor coincidencia de una plantilla, en coordenadas del cuadro.
#[derive(Clone, Debug)]
pub struct Resultado {
    pub nombre: String,
    pub puntaje: f32,
    /// Centro de la coincidencia.
    pub x: usize,
    pub y: usize,
    /// Ancho usado entre ancho original de la plantilla.
    pub escala: f32,
}

#[derive(Clone, Copy, Debug)]
pub struct Region {
    pub x: usize,
    pub y: usize,
    pub ancho: usize,
    pub alto: usize,
}

impl Fuente {
    /// `capturas`: carpeta cuyos PNG se recorren en orden de nombre.
    /// `plantillas`: carpeta de PNG; cada archivo es una plantilla que se llama como el archivo sin extensión.
    pub fn abrir_carpeta(capturas: &Path, plantillas: Option<&Path>) -> Result<Fuente, String> {
        let archivos = pngs(capturas)?;
        if archivos.is_empty() {
            return Err(format!("{}: no hay PNG", capturas.display()));
        }
        let plantillas = match plantillas {
            Some(dir) => pngs(dir)?
                .iter()
                .map(|ruta| {
                    let nombre = ruta.file_stem().unwrap().to_string_lossy().into_owned();
                    Cuadro::cargar_png(ruta).map(|c| Plantilla::nueva(nombre, c.gris))
                })
                .collect::<Result<_, _>>()?,
            None => Vec::new(),
        };
        Ok(Fuente { archivos, siguiente: 0, cuadro: None, plantillas })
    }

    /// Avanza al siguiente cuadro. `None` cuando la carpeta se acabó.
    pub fn capturar(&mut self) -> Result<Option<&Cuadro>, String> {
        let Some(ruta) = self.archivos.get(self.siguiente) else {
            return Ok(None);
        };
        let cuadro = Cuadro::cargar_png(ruta)?;
        self.siguiente += 1;
        Ok(Some(self.cuadro.insert(cuadro)))
    }

    pub fn cuadro(&self) -> Option<&Cuadro> {
        self.cuadro.as_ref()
    }

    /// Busca todas las plantillas en `region` del cuadro actual. Ordenado de mayor a menor puntaje;
    /// las plantillas que no caben a ningún ancho no aparecen.
    pub fn comparar(
        &mut self,
        region: Region,
        normalizar: bool,
        anchos: impl Iterator<Item = usize> + Clone,
    ) -> Result<Vec<Resultado>, String> {
        let cuadro = self.cuadro.as_ref().ok_or("no hay cuadro: llama primero a capturar")?;
        let Region { x, y, ancho, alto } = region;
        if ancho == 0 || alto == 0 || x + ancho > cuadro.gris.ancho || y + alto > cuadro.gris.alto {
            return Err(format!(
                "región {x},{y} {ancho}x{alto} fuera del cuadro {}x{}",
                cuadro.gris.ancho, cuadro.gris.alto
            ));
        }
        let mut celda = cuadro.gris.recorte(x, y, x + ancho, y + alto);
        if normalizar {
            celda = celda.normalizar();
        }

        let mut resultados: Vec<Resultado> = self
            .plantillas
            .iter_mut()
            .filter_map(|p| {
                let ancho_original = p.ancho();
                let Coincidencia { puntaje, x: cx, y: cy, ancho: w, alto: h } = p.mejor_escala(&celda, anchos.clone())?;
                Some(Resultado {
                    nombre: p.nombre.clone(),
                    puntaje,
                    x: x + cx + w / 2,
                    y: y + cy + h / 2,
                    escala: w as f32 / ancho_original as f32,
                })
            })
            .collect();
        resultados.sort_by(|a, b| b.puntaje.total_cmp(&a.puntaje));
        Ok(resultados)
    }
}

fn pngs(dir: &Path) -> Result<Vec<PathBuf>, String> {
    let mut archivos: Vec<PathBuf> = std::fs::read_dir(dir)
        .map_err(|e| format!("{}: {e}", dir.display()))?
        .filter_map(|e| e.ok().map(|e| e.path()))
        .filter(|p| p.is_file() && p.extension().is_some_and(|e| e.eq_ignore_ascii_case("png")))
        .collect();
    archivos.sort();
    Ok(archivos)
}

use std::path::{Path, PathBuf};
use std::time::Duration;

use crate::captura::Ventana;
use crate::comparar::{Coincidencia, Plantilla};
use crate::imagen::Cuadro;

/// Prefijo de `vf_open` para capturar una ventana en vivo en lugar de leer una carpeta.
pub const PREFIJO_VENTANA: &str = "ventana:";

/// Cuánto espera `capturar` un cuadro nuevo de la ventana antes de repetir el último.
const ESPERA_CUADRO: Duration = Duration::from_millis(500);

enum Origen {
    Carpeta { archivos: Vec<PathBuf>, siguiente: usize },
    Ventana(Ventana),
}

/// De dónde salen los cuadros: una carpeta de PNG o la ventana del juego en vivo.
pub struct Fuente {
    origen: Origen,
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
    /// `origen`: `ventana:<título exacto>` para capturar en vivo, un PNG suelto, o una carpeta cuyos PNG se
    /// recorren en orden de nombre. `plantillas`: carpeta de PNG; cada archivo es una plantilla que se llama como el
    /// archivo sin extensión.
    pub fn abrir(origen: &str, plantillas: Option<&Path>) -> Result<Fuente, String> {
        let plantillas = match plantillas {
            Some(dir) => cargar_plantillas(dir)?,
            None => Vec::new(),
        };
        let origen = match origen.strip_prefix(PREFIJO_VENTANA) {
            Some(titulo) => Origen::Ventana(Ventana::abrir(titulo)?),
            None => {
                let dir = Path::new(origen);
                let archivos = if dir.is_file() { vec![dir.to_path_buf()] } else { pngs(dir)? };
                if archivos.is_empty() {
                    return Err(format!("{}: no hay PNG", dir.display()));
                }
                Origen::Carpeta { archivos, siguiente: 0 }
            }
        };
        Ok(Fuente { origen, cuadro: None, plantillas })
    }

    pub fn abrir_carpeta(capturas: &Path, plantillas: Option<&Path>) -> Result<Fuente, String> {
        let origen = capturas.to_str().ok_or_else(|| format!("{}: ruta no es UTF-8", capturas.display()))?;
        Fuente::abrir(origen, plantillas)
    }

    /// Avanza al siguiente cuadro. `None` cuando la carpeta se acabó; una ventana nunca se acaba.
    pub fn capturar(&mut self) -> Result<Option<&Cuadro>, String> {
        let cuadro = match &mut self.origen {
            Origen::Carpeta { archivos, siguiente } => {
                let Some(ruta) = archivos.get(*siguiente) else {
                    return Ok(None);
                };
                let cuadro = Cuadro::cargar_png(ruta)?;
                *siguiente += 1;
                cuadro
            }
            Origen::Ventana(v) => v.capturar(ESPERA_CUADRO)?,
        };
        Ok(Some(self.cuadro.insert(cuadro)))
    }

    pub fn cuadro(&self) -> Option<&Cuadro> {
        self.cuadro.as_ref()
    }

    /// Busca todas las plantillas en `region` del cuadro actual. Ordenado de mayor a menor puntaje;
    /// las plantillas que no caben a ningún ancho no aparecen.
    /// Guarda en color una región del cuadro actual. Las plantillas cargadas no cambian: para probar una
    /// plantilla recién guardada hay que abrir otra fuente.
    pub fn guardar_region(&self, region: Region, ruta: &Path) -> Result<(), String> {
        let cuadro = self.cuadro.as_ref().ok_or("no hay cuadro: llama primero a capturar")?;
        cuadro.guardar_recorte_png(ruta, region.x, region.y, region.ancho, region.alto)
    }

    pub fn comparar(
        &mut self,
        region: Region,
        normalizar: bool,
        anchos: impl Iterator<Item = usize> + Clone,
        solo: Option<&str>,
    ) -> Result<Vec<Resultado>, String> {
        if let Some(nombre) = solo
            && !self.plantillas.iter().any(|p| p.nombre == nombre)
        {
            return Err(format!("no hay plantilla \"{nombre}\""));
        }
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
            .filter(|p| solo.is_none_or(|n| p.nombre == n))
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

fn cargar_plantillas(dir: &Path) -> Result<Vec<Plantilla>, String> {
    pngs(dir)?
        .iter()
        .map(|ruta| {
            let nombre = ruta.file_stem().unwrap().to_string_lossy().into_owned();
            Cuadro::cargar_png(ruta).map(|c| Plantilla::nueva(nombre, c.gris))
        })
        .collect()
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

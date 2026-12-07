use std::collections::HashMap;

use crate::imagen::Gris;

/// Mejor coincidencia de una plantilla dentro de una imagen.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Coincidencia {
    pub puntaje: f32,
    /// Esquina superior izquierda de la plantilla, en píxeles de la imagen.
    pub x: usize,
    pub y: usize,
    /// Tamaño de la plantilla escalada que dio el puntaje.
    pub ancho: usize,
    pub alto: usize,
}

/// Correlación normalizada de media cero (`TM_CCOEFF_NORMED`): devuelve el máximo sobre todas
/// las posiciones. `None` si la plantilla no cabe.
pub fn correlacion_maxima(img: &Gris, tpl: &Gris) -> Option<(f32, usize, usize)> {
    if tpl.ancho > img.ancho || tpl.alto > img.alto || tpl.px.is_empty() {
        return None;
    }
    let n = tpl.px.len() as f64;
    let media_t = tpl.px.iter().map(|&v| v as f64).sum::<f64>() / n;
    let t: Vec<f32> = tpl.px.iter().map(|&v| (v as f64 - media_t) as f32).collect();
    let norma_t = t.iter().map(|&v| (v as f64).powi(2)).sum::<f64>().sqrt();

    let (s1, s2) = integrales(img);
    let w1 = img.ancho + 1;
    let suma = |s: &[f64], x: usize, y: usize| {
        let (x1, y1) = (x + tpl.ancho, y + tpl.alto);
        s[y1 * w1 + x1] - s[y * w1 + x1] - s[y1 * w1 + x] + s[y * w1 + x]
    };

    let mut mejor = (f32::NEG_INFINITY, 0, 0);
    for y in 0..=img.alto - tpl.alto {
        for x in 0..=img.ancho - tpl.ancho {
            let puntaje = if norma_t < f64::EPSILON {
                1.0
            } else {
                let mut num = 0f64;
                for ty in 0..tpl.alto {
                    let fila_i = &img.px[(y + ty) * img.ancho + x..][..tpl.ancho];
                    let fila_t = &t[ty * tpl.ancho..][..tpl.ancho];
                    num += punto(fila_i, fila_t) as f64;
                }
                let si = suma(&s1, x, y);
                let varianza = (suma(&s2, x, y) - si * si / n).max(0.0);
                acotar(num, varianza.sqrt() * norma_t)
            };
            if puntaje > mejor.0 {
                mejor = (puntaje, x, y);
            }
        }
    }
    Some(mejor)
}

/// Producto punto de una fila. Ocho acumuladores separados dejan al compilador usar SIMD: con uno solo,
/// el orden estricto de la suma en coma flotante lo obliga a ir píxel por píxel.
fn punto(img: &[u8], tpl: &[f32]) -> f32 {
    let (bloques_i, bloques_t) = (img.chunks_exact(8), tpl.chunks_exact(8));
    let resto: f32 = bloques_i.remainder().iter().zip(bloques_t.remainder()).map(|(&i, &t)| i as f32 * t).sum();
    let mut acc = [0f32; 8];
    for (bi, bt) in bloques_i.zip(bloques_t) {
        for k in 0..8 {
            acc[k] += bi[k] as f32 * bt[k];
        }
    }
    acc.iter().sum::<f32>() + resto
}

/// Mismo manejo de denominadores pequeños que OpenCV.
fn acotar(num: f64, t: f64) -> f32 {
    (if num.abs() < t {
        num / t
    } else if num.abs() < t * 1.125 {
        num.signum()
    } else {
        0.0
    }) as f32
}

/// Imágenes integrales de los valores y de sus cuadrados, con una fila y columna de ceros.
fn integrales(img: &Gris) -> (Vec<f64>, Vec<f64>) {
    let w1 = img.ancho + 1;
    let mut s1 = vec![0f64; w1 * (img.alto + 1)];
    let mut s2 = s1.clone();
    for y in 0..img.alto {
        let (mut f1, mut f2) = (0f64, 0f64);
        for x in 0..img.ancho {
            let v = img.en(x, y) as f64;
            f1 += v;
            f2 += v * v;
            s1[(y + 1) * w1 + x + 1] = s1[y * w1 + x + 1] + f1;
            s2[(y + 1) * w1 + x + 1] = s2[y * w1 + x + 1] + f2;
        }
    }
    (s1, s2)
}

/// Plantilla con sus versiones reducidas en caché: se escala una vez por ancho, no en cada búsqueda.
#[derive(Debug)]
pub struct Plantilla {
    pub nombre: String,
    original: Gris,
    reducidas: HashMap<usize, Option<Gris>>,
}

impl Plantilla {
    pub fn nueva(nombre: impl Into<String>, original: Gris) -> Plantilla {
        Plantilla { nombre: nombre.into(), original, reducidas: HashMap::new() }
    }

    pub fn ancho(&self) -> usize {
        self.original.ancho
    }

    /// `None` si `ancho` supera al original: ampliar no está implementado.
    fn reducida(&mut self, ancho: usize) -> Option<&Gris> {
        let original = &self.original;
        self.reducidas
            .entry(ancho)
            .or_insert_with(|| (ancho <= original.ancho).then(|| original.reducir(ancho as f64 / original.ancho as f64)))
            .as_ref()
    }

    /// Prueba la plantilla reducida a cada ancho de `anchos` y devuelve la mejor coincidencia.
    /// Solo cuentan los tamaños estrictamente menores que la imagen, como en la referencia de Python.
    pub fn mejor_escala(&mut self, img: &Gris, anchos: impl IntoIterator<Item = usize>) -> Option<Coincidencia> {
        let mut mejor: Option<Coincidencia> = None;
        for ancho in anchos {
            let Some(k) = self.reducida(ancho) else { continue };
            if k.alto >= img.alto || k.ancho >= img.ancho {
                continue;
            }
            if let Some((puntaje, x, y)) = correlacion_maxima(img, k)
                && mejor.is_none_or(|m| puntaje > m.puntaje)
            {
                mejor = Some(Coincidencia { puntaje, x, y, ancho: k.ancho, alto: k.alto });
            }
        }
        mejor
    }
}

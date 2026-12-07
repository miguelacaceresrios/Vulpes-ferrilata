use std::fs::File;
use std::io::BufReader;
use std::path::Path;

/// Imagen de un canal, 8 bits, fila por fila.
#[derive(Clone, Debug)]
pub struct Gris {
    pub ancho: usize,
    pub alto: usize,
    pub px: Vec<u8>,
}

impl Gris {
    pub fn en(&self, x: usize, y: usize) -> u8 {
        self.px[y * self.ancho + x]
    }

    /// Carga un PNG y se queda con el máximo de los canales de color (el alfa se ignora).
    pub fn cargar_png(ruta: &Path) -> Result<Gris, String> {
        let archivo = File::open(ruta).map_err(|e| format!("{}: {e}", ruta.display()))?;
        let mut dec = png::Decoder::new(BufReader::new(archivo));
        dec.set_transformations(png::Transformations::normalize_to_color8());
        let mut lector = dec.read_info().map_err(|e| format!("{}: {e}", ruta.display()))?;
        let mut buf = vec![0; lector.output_buffer_size().ok_or("PNG demasiado grande")?];
        let info = lector.next_frame(&mut buf).map_err(|e| format!("{}: {e}", ruta.display()))?;

        let canales = info.color_type.samples();
        let color = match info.color_type {
            png::ColorType::GrayscaleAlpha | png::ColorType::Rgba => canales - 1,
            _ => canales,
        };
        let (ancho, alto) = (info.width as usize, info.height as usize);
        let mut px = Vec::with_capacity(ancho * alto);
        for fila in buf[..info.buffer_size()].chunks_exact(info.line_size) {
            for p in fila[..ancho * canales].chunks_exact(canales) {
                px.push(*p[..color].iter().max().unwrap());
            }
        }
        Ok(Gris { ancho, alto, px })
    }

    /// Copia el rectángulo [x0, x1) × [y0, y1).
    pub fn recorte(&self, x0: usize, y0: usize, x1: usize, y1: usize) -> Gris {
        assert!(x0 <= x1 && x1 <= self.ancho && y0 <= y1 && y1 <= self.alto, "recorte fuera de la imagen");
        let mut px = Vec::with_capacity((x1 - x0) * (y1 - y0));
        for y in y0..y1 {
            px.extend_from_slice(&self.px[y * self.ancho + x0..y * self.ancho + x1]);
        }
        Gris { ancho: x1 - x0, alto: y1 - y0, px }
    }

    /// Recorte por fracciones, truncando igual que `int(f * lado)` en Python.
    pub fn recorte_relativo(&self, x0: f64, y0: f64, x1: f64, y1: f64) -> Gris {
        let (w, h) = (self.ancho as f64, self.alto as f64);
        self.recorte((x0 * w) as usize, (y0 * h) as usize, (x1 * w) as usize, (y1 * h) as usize)
    }

    /// Estira el rango [mín, máx] a [0, 255], como `cv2.normalize(..., NORM_MINMAX)`.
    pub fn normalizar(&self) -> Gris {
        let min = *self.px.iter().min().unwrap_or(&0);
        let max = *self.px.iter().max().unwrap_or(&0);
        let escala = if max > min { 255.0 / (max - min) as f64 } else { 0.0 };
        let desplazamiento = -(min as f64) * escala;
        let (escala, desplazamiento) = (escala as f32, desplazamiento as f32);
        let px = self.px.iter().map(|&v| saturar(v as f32 * escala + desplazamiento)).collect();
        Gris { ancho: self.ancho, alto: self.alto, px }
    }

    /// Reduce por promedio de área, como `cv2.resize(..., fx=f, fy=f, INTER_AREA)` con f <= 1.
    pub fn reducir(&self, f: f64) -> Gris {
        assert!(f > 0.0 && f <= 1.0, "reducir solo admite 0 < f <= 1");
        let ancho = (self.ancho as f64 * f).round_ties_even() as usize;
        let alto = (self.alto as f64 * f).round_ties_even() as usize;
        let escala = 1.0 / f;
        let tx = tabla_area(self.ancho, ancho, escala);
        let ty = tabla_area(self.alto, alto, escala);

        let mut px = Vec::with_capacity(ancho * alto);
        let mut fila = vec![0f32; ancho];
        for pesos_y in &ty {
            let mut acum = vec![0f32; ancho];
            for &(sy, wy) in pesos_y {
                for (dx, pesos_x) in tx.iter().enumerate() {
                    fila[dx] = pesos_x.iter().map(|&(sx, wx)| self.en(sx, sy) as f32 * wx).sum();
                }
                for (a, v) in acum.iter_mut().zip(&fila) {
                    *a += v * wy;
                }
            }
            px.extend(acum.into_iter().map(saturar));
        }
        Gris { ancho, alto, px }
    }
}

/// Píxeles de origen y peso de cada píxel de destino; sigue `computeResizeAreaTab` de OpenCV.
fn tabla_area(origen: usize, destino: usize, escala: f64) -> Vec<Vec<(usize, f32)>> {
    (0..destino)
        .map(|d| {
            let f1 = d as f64 * escala;
            let f2 = f1 + escala;
            let celda = escala.min(origen as f64 - f1);
            let s2 = (f2.floor() as usize).min(origen - 1);
            let s1 = (f1.ceil() as usize).min(s2);
            let mut pesos = Vec::new();
            if s1 as f64 - f1 > 1e-3 {
                pesos.push((s1 - 1, ((s1 as f64 - f1) / celda) as f32));
            }
            for s in s1..s2 {
                pesos.push((s, (1.0 / celda) as f32));
            }
            if f2 - s2 as f64 > 1e-3 {
                pesos.push((s2, ((f2 - s2 as f64).min(1.0).min(celda) / celda) as f32));
            }
            pesos
        })
        .collect()
}

/// Redondeo a par y recorte a [0, 255], como `saturate_cast<uchar>` de OpenCV.
fn saturar(v: f32) -> u8 {
    v.round_ties_even().clamp(0.0, 255.0) as u8
}

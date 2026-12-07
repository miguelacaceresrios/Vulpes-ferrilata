use std::fs::File;
use std::io::{BufReader, BufWriter};
use std::path::Path;

/// Cuadro en color RGB de 8 bits, más su versión gris para comparar.
#[derive(Clone, Debug)]
pub struct Cuadro {
    pub rgb: Vec<u8>,
    pub gris: Gris,
}

impl Cuadro {
    /// Carga un PNG de cualquier tipo de color como RGB de 8 bits; el alfa se ignora.
    pub fn cargar_png(ruta: &Path) -> Result<Cuadro, String> {
        let error = |e: &dyn std::fmt::Display| format!("{}: {e}", ruta.display());
        let archivo = File::open(ruta).map_err(|e| error(&e))?;
        let mut dec = png::Decoder::new(BufReader::new(archivo));
        dec.set_transformations(png::Transformations::normalize_to_color8());
        let mut lector = dec.read_info().map_err(|e| error(&e))?;
        let mut buf = vec![0; lector.output_buffer_size().ok_or_else(|| error(&"PNG demasiado grande"))?];
        let info = lector.next_frame(&mut buf).map_err(|e| error(&e))?;

        let canales = info.color_type.samples();
        let es_gris = matches!(info.color_type, png::ColorType::Grayscale | png::ColorType::GrayscaleAlpha);
        let (ancho, alto) = (info.width as usize, info.height as usize);
        let mut rgb = Vec::with_capacity(ancho * alto * 3);
        for fila in buf[..info.buffer_size()].chunks_exact(info.line_size) {
            for p in fila[..ancho * canales].chunks_exact(canales) {
                if es_gris {
                    rgb.extend_from_slice(&[p[0]; 3]);
                } else {
                    rgb.extend_from_slice(&p[..3]);
                }
            }
        }
        // Máximo de los canales: la referencia lo usa para que el color del icono no importe.
        let px = rgb.chunks_exact(3).map(|p| p[0].max(p[1]).max(p[2])).collect();
        Ok(Cuadro { rgb, gris: Gris { ancho, alto, px } })
    }

    pub fn guardar_png(&self, ruta: &Path) -> Result<(), String> {
        guardar(ruta, self.gris.ancho, self.gris.alto, png::ColorType::Rgb, &self.rgb)
    }

    /// Guarda en color el rectángulo de `ancho` × `alto` que empieza en (`x`, `y`).
    pub fn guardar_recorte_png(&self, ruta: &Path, x: usize, y: usize, ancho: usize, alto: usize) -> Result<(), String> {
        let (w, h) = (self.gris.ancho, self.gris.alto);
        if ancho == 0 || alto == 0 || x + ancho > w || y + alto > h {
            return Err(format!("recorte {x},{y} {ancho}x{alto} fuera del cuadro {w}x{h}"));
        }
        let mut rgb = Vec::with_capacity(ancho * alto * 3);
        for fila in y..y + alto {
            rgb.extend_from_slice(&self.rgb[(fila * w + x) * 3..(fila * w + x + ancho) * 3]);
        }
        guardar(ruta, ancho, alto, png::ColorType::Rgb, &rgb)
    }
}

fn guardar(ruta: &Path, ancho: usize, alto: usize, color: png::ColorType, datos: &[u8]) -> Result<(), String> {
    let error = |e: &dyn std::fmt::Display| format!("{}: {e}", ruta.display());
    let archivo = File::create(ruta).map_err(|e| error(&e))?;
    let mut enc = png::Encoder::new(BufWriter::new(archivo), ancho as u32, alto as u32);
    enc.set_color(color);
    enc.set_depth(png::BitDepth::Eight);
    let mut escritor = enc.write_header().map_err(|e| error(&e))?;
    escritor.write_image_data(datos).map_err(|e| error(&e))?;
    escritor.finish().map_err(|e| error(&e))
}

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

    /// Carga un PNG y se queda con el máximo de los canales de color.
    pub fn cargar_png(ruta: &Path) -> Result<Gris, String> {
        Cuadro::cargar_png(ruta).map(|c| c.gris)
    }

    pub fn guardar_png(&self, ruta: &Path) -> Result<(), String> {
        guardar(ruta, self.ancho, self.alto, png::ColorType::Grayscale, &self.px)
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

//! Captura en vivo del área cliente de una ventana con Windows Graphics Capture.
//! Solo lee píxeles: no envía entradas ni cambia el foco.

use std::ffi::c_void;
use std::sync::Arc;
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering};
use std::time::{Duration, Instant};

use std::sync::{Mutex, MutexGuard};
use windows_capture::capture::{CaptureControl, Context, GraphicsCaptureApiHandler};
use windows_capture::frame::Frame;
use windows_capture::graphics_capture_api::InternalCaptureControl;
use windows_capture::settings::{
    ColorFormat, CursorCaptureSettings, DirtyRegionSettings, DrawBorderSettings, MinimumUpdateIntervalSettings,
    SecondaryWindowSettings, Settings,
};
use windows_capture::window::Window;

use crate::imagen::{Cuadro, Gris};

/// Último cuadro recibido, en RGBA tal como llega; se convierte solo cuando alguien lo pide.
struct Crudo {
    ancho: usize,
    alto: usize,
    rgba: Vec<u8>,
    numero: u64,
}

#[derive(Default)]
struct Compartido {
    ultimo: Mutex<Option<Crudo>>,
    cerrada: AtomicBool,
    recibidos: AtomicU64,
    error: Mutex<Option<String>>,
}

struct Receptor {
    hwnd: usize,
    compartido: Arc<Compartido>,
    numero: u64,
    sin_relleno: Vec<u8>,
}

impl GraphicsCaptureApiHandler for Receptor {
    type Flags = (usize, Arc<Compartido>);
    type Error = String;

    fn new(ctx: Context<Self::Flags>) -> Result<Self, String> {
        let (hwnd, compartido) = ctx.flags;
        Ok(Receptor { hwnd, compartido, numero: 0, sin_relleno: Vec::new() })
    }

    fn on_frame_arrived(&mut self, frame: &mut Frame, _: InternalCaptureControl) -> Result<(), String> {
        self.compartido.recibidos.fetch_add(1, Ordering::Relaxed);
        // La ventana puede moverse o cambiar de tamaño: el recorte se recalcula en cada cuadro.
        let Some((x, y, w, h)) = area_cliente(self.hwnd as *mut c_void) else {
            *self.compartido.error.bloquear() = Some("no se pudo leer el área cliente de la ventana".into());
            return Ok(());
        };
        let (x1, y1) = ((x + w).min(frame.width()), (y + h).min(frame.height()));
        if x >= x1 || y >= y1 {
            *self.compartido.error.bloquear() = Some(format!(
                "área cliente {x},{y} {w}x{h} fuera del cuadro {}x{}",
                frame.width(),
                frame.height()
            ));
            return Ok(());
        }
        let buf = match frame.buffer_crop(x, y, x1, y1) {
            Ok(b) => b,
            Err(e) => {
                *self.compartido.error.bloquear() = Some(format!("leer cuadro: {e}"));
                return Ok(());
            }
        };
        let (ancho, alto) = (buf.width() as usize, buf.height() as usize);
        let rgba = buf.as_nopadding_buffer(&mut self.sin_relleno).to_vec();
        self.numero += 1;
        *self.compartido.ultimo.bloquear() = Some(Crudo { ancho, alto, rgba, numero: self.numero });
        Ok(())
    }

    fn on_closed(&mut self) -> Result<(), String> {
        self.compartido.cerrada.store(true, Ordering::SeqCst);
        Ok(())
    }
}

pub struct Ventana {
    control: Option<CaptureControl<Receptor, String>>,
    compartido: Arc<Compartido>,
    ultimo_entregado: u64,
}

impl Ventana {
    /// Empieza a capturar la ventana cuyo título es exactamente `titulo`.
    pub fn abrir(titulo: &str) -> Result<Ventana, String> {
        let ventana = Window::from_name(titulo).map_err(|e| format!("ventana \"{titulo}\": {e}"))?;
        let hwnd = ventana.as_raw_hwnd() as usize;
        let compartido = Arc::new(Compartido::default());
        let ajustes = Settings::new(
            ventana,
            CursorCaptureSettings::WithoutCursor,
            DrawBorderSettings::WithoutBorder,
            SecondaryWindowSettings::Default,
            // Hasta 20 cuadros por segundo: de sobra para leer menús y no gasta CPU de más.
            MinimumUpdateIntervalSettings::Custom(Duration::from_millis(50)),
            DirtyRegionSettings::Default,
            ColorFormat::Rgba8,
            (hwnd, compartido.clone()),
        );
        let control = Receptor::start_free_threaded(ajustes).map_err(|e| format!("iniciar captura: {e}"))?;
        Ok(Ventana { control: Some(control), compartido, ultimo_entregado: 0 })
    }

    /// Devuelve un cuadro más nuevo que el anterior entregado; espera hasta `espera` a que llegue.
    /// Si el juego no cambia nada en pantalla, Windows no manda cuadros nuevos: entonces repite el último.
    pub fn capturar(&mut self, espera: Duration) -> Result<Cuadro, String> {
        let limite = Instant::now() + espera;
        loop {
            if self.compartido.cerrada.load(Ordering::SeqCst) {
                return Err("la ventana se cerró".into());
            }
            if self.control.as_ref().is_some_and(|c| c.is_finished()) {
                let control = self.control.take().unwrap();
                return Err(match control.wait() {
                    Ok(()) => "la captura terminó sin error".into(),
                    Err(e) => format!("la captura falló: {e}"),
                });
            }
            if self.control.is_none() {
                return Err("la captura ya no está activa".into());
            }
            if let Some(e) = self.compartido.error.bloquear().take() {
                return Err(e);
            }
            {
                let ultimo = self.compartido.ultimo.bloquear();
                if let Some(c) = ultimo.as_ref()
                    && (c.numero > self.ultimo_entregado || Instant::now() >= limite)
                {
                    self.ultimo_entregado = c.numero;
                    return Ok(a_cuadro(c));
                }
            }
            if Instant::now() >= limite {
                return Err(format!(
                    "no llegó ningún cuadro (Windows entregó {}): ¿la ventana está minimizada?",
                    self.compartido.recibidos.load(Ordering::Relaxed)
                ));
            }
            std::thread::sleep(Duration::from_millis(5));
        }
    }
}

impl Drop for Ventana {
    fn drop(&mut self) {
        if let Some(c) = self.control.take() {
            let _ = c.stop();
        }
    }
}

fn a_cuadro(c: &Crudo) -> Cuadro {
    let mut rgb = Vec::with_capacity(c.ancho * c.alto * 3);
    let mut px = Vec::with_capacity(c.ancho * c.alto);
    for p in c.rgba.chunks_exact(4) {
        rgb.extend_from_slice(&p[..3]);
        px.push(p[0].max(p[1]).max(p[2]));
    }
    Cuadro { rgb, gris: Gris { ancho: c.ancho, alto: c.alto, px } }
}

#[repr(C)]
#[derive(Default)]
struct Rect {
    left: i32,
    top: i32,
    right: i32,
    bottom: i32,
}

#[repr(C)]
#[derive(Default)]
struct Punto {
    x: i32,
    y: i32,
}

#[link(name = "user32")]
unsafe extern "system" {
    fn GetClientRect(hwnd: *mut c_void, rect: *mut Rect) -> i32;
    fn ClientToScreen(hwnd: *mut c_void, punto: *mut Punto) -> i32;
}

#[link(name = "dwmapi")]
unsafe extern "system" {
    fn DwmGetWindowAttribute(hwnd: *mut c_void, atributo: u32, valor: *mut c_void, tamano: u32) -> i32;
}

const DWMWA_EXTENDED_FRAME_BOUNDS: u32 = 9;

/// Área cliente relativa al cuadro capturado: x, y, ancho, alto.
/// El cuadro de Graphics Capture empieza en los límites visibles de la ventana (sin el borde invisible
/// de redimensionado), así que el desplazamiento se mide contra DWMWA_EXTENDED_FRAME_BOUNDS.
fn area_cliente(hwnd: *mut c_void) -> Option<(u32, u32, u32, u32)> {
    let (mut marco, mut cliente, mut origen) = (Rect::default(), Rect::default(), Punto::default());
    // SAFETY: punteros a estructuras locales del tamaño que piden las funciones.
    unsafe {
        if DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, (&raw mut marco).cast(), size_of::<Rect>() as u32) != 0
            || GetClientRect(hwnd, &mut cliente) == 0
            || ClientToScreen(hwnd, &mut origen) == 0
        {
            return None;
        }
    }
    // Un desplazamiento negativo de 1–2 px aparece cuando el área cliente toca el borde visible.
    let (x, y) = ((origen.x - marco.left).max(0), (origen.y - marco.top).max(0));
    (cliente.right > 0 && cliente.bottom > 0).then(|| (x as u32, y as u32, cliente.right as u32, cliente.bottom as u32))
}

/// Un pánico dentro del hilo de captura no debe dejar el mutex inservible: se sigue con el dato.
trait Bloquear<T> {
    fn bloquear(&self) -> MutexGuard<'_, T>;
}

impl<T> Bloquear<T> for Mutex<T> {
    fn bloquear(&self) -> MutexGuard<'_, T> {
        self.lock().unwrap_or_else(|e| e.into_inner())
    }
}

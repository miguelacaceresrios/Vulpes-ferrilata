//! Las funciones que ve C#. Reglas del borde:
//! - Todas devuelven un código entero (`VF_OK` = 0) y, si fallan, dejan el texto del error en `err`.
//! - Los textos entran como UTF-8 terminado en NUL.
//! - Los buffers de salida los reserva C#. La fuente la reserva Rust y solo la libera `vf_close`.
//! - Una fuente no es segura entre hilos: úsala desde uno solo.

use std::ffi::{CStr, c_char};
use std::panic::{AssertUnwindSafe, catch_unwind};
use std::path::Path;

use crate::fuente::{Fuente, Region};

pub const VF_OK: i32 = 0;
/// `vf_capture`: la carpeta no tiene más cuadros.
pub const VF_FIN: i32 = 1;
pub const VF_ARGUMENTO: i32 = -1;
pub const VF_ERROR: i32 = -2;
pub const VF_PANICO: i32 = -3;

pub const VF_NOMBRE_MAX: usize = 64;

#[repr(C)]
#[derive(Clone, Copy, Debug)]
pub struct VfResultado {
    /// UTF-8 terminado en NUL; se corta si no cabe.
    pub nombre: [u8; VF_NOMBRE_MAX],
    pub puntaje: f32,
    /// Centro de la coincidencia en el cuadro.
    pub x: i32,
    pub y: i32,
    pub escala: f32,
}

type Fallo = (i32, String);

fn argumento(msg: impl Into<String>) -> Fallo {
    (VF_ARGUMENTO, msg.into())
}

/// Ejecuta `f` sin dejar escapar pánicos a C# y traduce el resultado a código + texto.
fn proteger(err: *mut u8, err_len: usize, f: impl FnOnce() -> Result<i32, Fallo>) -> i32 {
    let (codigo, msg) = match catch_unwind(AssertUnwindSafe(f)) {
        Ok(Ok(codigo)) => return codigo,
        Ok(Err(fallo)) => fallo,
        Err(p) => {
            let detalle = p
                .downcast_ref::<&str>()
                .map(|s| s.to_string())
                .or_else(|| p.downcast_ref::<String>().cloned())
                .unwrap_or_default();
            (VF_PANICO, format!("pánico en vulpes-vision: {detalle}"))
        }
    };
    // SAFETY: C# garantiza que `err` apunta a `err_len` bytes escribibles o es nulo.
    unsafe { copiar_texto(&msg, err, err_len) };
    codigo
}

/// Copia `texto` como UTF-8 terminado en NUL, cortando en un límite de carácter.
unsafe fn copiar_texto(texto: &str, destino: *mut u8, capacidad: usize) {
    if destino.is_null() || capacidad == 0 {
        return;
    }
    let mut n = texto.len().min(capacidad - 1);
    while !texto.is_char_boundary(n) {
        n -= 1;
    }
    // SAFETY: n + 1 <= capacidad.
    unsafe {
        std::ptr::copy_nonoverlapping(texto.as_ptr(), destino, n);
        *destino.add(n) = 0;
    }
}

unsafe fn texto<'a>(p: *const c_char, que: &str) -> Result<Option<&'a str>, Fallo> {
    if p.is_null() {
        return Ok(None);
    }
    // SAFETY: C# pasa un texto terminado en NUL que vive durante la llamada.
    let s = unsafe { CStr::from_ptr(p) };
    s.to_str().map(Some).map_err(|_| argumento(format!("{que} no es UTF-8 válido")))
}

unsafe fn fuente<'a>(p: *mut Fuente) -> Result<&'a mut Fuente, Fallo> {
    // SAFETY: `p` es nulo o viene de `vf_open` y no se ha cerrado.
    unsafe { p.as_mut() }.ok_or_else(|| argumento("fuente nula"))
}

/// Abre una fuente: `capturas` es una carpeta de PNG, un PNG suelto o `ventana:<título exacto>` para
/// capturar en vivo.
/// `plantillas` puede ser nulo (sin plantillas).
/// En éxito escribe la fuente en `*salida`; libérala con `vf_close`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn vf_open(
    capturas: *const c_char,
    plantillas: *const c_char,
    salida: *mut *mut Fuente,
    err: *mut u8,
    err_len: usize,
) -> i32 {
    proteger(err, err_len, || {
        if salida.is_null() {
            return Err(argumento("salida nula"));
        }
        let capturas = unsafe { texto(capturas, "capturas") }?.ok_or_else(|| argumento("capturas nulo"))?;
        let plantillas = unsafe { texto(plantillas, "plantillas") }?;
        let f = Fuente::abrir(capturas, plantillas.map(Path::new)).map_err(|e| (VF_ERROR, e))?;
        // SAFETY: comprobado no nulo arriba.
        unsafe { *salida = Box::into_raw(Box::new(f)) };
        Ok(VF_OK)
    })
}

/// Toma el siguiente cuadro. Si `guardar` no es nulo, lo escribe como PNG en esa ruta.
/// `ancho` y `alto` pueden ser nulos. Devuelve `VF_FIN` cuando una carpeta no tiene más cuadros.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn vf_capture(
    fuente_ptr: *mut Fuente,
    guardar: *const c_char,
    ancho: *mut i32,
    alto: *mut i32,
    err: *mut u8,
    err_len: usize,
) -> i32 {
    proteger(err, err_len, || {
        let f = unsafe { fuente(fuente_ptr) }?;
        let guardar = unsafe { texto(guardar, "guardar") }?;
        let Some(cuadro) = f.capturar().map_err(|e| (VF_ERROR, e))? else {
            return Ok(VF_FIN);
        };
        if let Some(ruta) = guardar {
            cuadro.guardar_png(Path::new(ruta)).map_err(|e| (VF_ERROR, e))?;
        }
        // SAFETY: nulos o punteros válidos que pone C#.
        unsafe {
            if let Some(a) = ancho.as_mut() {
                *a = cuadro.gris.ancho as i32;
            }
            if let Some(a) = alto.as_mut() {
                *a = cuadro.gris.alto as i32;
            }
        }
        Ok(VF_OK)
    })
}

/// Busca las plantillas en la región (`x`, `y`, `ancho`, `alto`) del cuadro actual, probando anchos
/// de plantilla de `ancho_min` a `ancho_max` cada `paso` px. Con `normalizar` distinto de 0, estira el
/// contraste de la región a 0–255 antes de comparar. Si `plantilla` no es nulo, solo prueba esa; un nombre
/// que no existe es un error, para que una errata en el pack no pase por "no se encontró".
/// Escribe hasta `capacidad` resultados de mayor a menor puntaje; `*cuantos` recibe el total encontrado,
/// que puede superar a `capacidad`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn vf_match(
    fuente_ptr: *mut Fuente,
    x: i32,
    y: i32,
    ancho: i32,
    alto: i32,
    normalizar: i32,
    ancho_min: i32,
    ancho_max: i32,
    paso: i32,
    plantilla: *const c_char,
    resultados: *mut VfResultado,
    capacidad: usize,
    cuantos: *mut usize,
    err: *mut u8,
    err_len: usize,
) -> i32 {
    proteger(err, err_len, || {
        let f = unsafe { fuente(fuente_ptr) }?;
        if x < 0 || y < 0 || ancho <= 0 || alto <= 0 {
            return Err(argumento(format!("región inválida {x},{y} {ancho}x{alto}")));
        }
        if ancho_min <= 0 || ancho_max < ancho_min || paso <= 0 {
            return Err(argumento(format!("anchos inválidos {ancho_min}..{ancho_max} paso {paso}")));
        }
        if resultados.is_null() && capacidad > 0 {
            return Err(argumento("resultados nulo con capacidad > 0"));
        }
        let solo = unsafe { texto(plantilla, "plantilla") }?;
        let region = Region { x: x as usize, y: y as usize, ancho: ancho as usize, alto: alto as usize };
        let anchos = (ancho_min as usize..=ancho_max as usize).step_by(paso as usize);
        let encontrados = f.comparar(region, normalizar != 0, anchos, solo).map_err(|e| (VF_ERROR, e))?;

        for (i, r) in encontrados.iter().take(capacidad).enumerate() {
            let mut nombre = [0u8; VF_NOMBRE_MAX];
            // SAFETY: `nombre` tiene VF_NOMBRE_MAX bytes.
            unsafe { copiar_texto(&r.nombre, nombre.as_mut_ptr(), VF_NOMBRE_MAX) };
            let salida = VfResultado { nombre, puntaje: r.puntaje, x: r.x as i32, y: r.y as i32, escala: r.escala };
            // SAFETY: i < capacidad y `resultados` tiene `capacidad` elementos.
            unsafe { resultados.add(i).write(salida) };
        }
        // SAFETY: nulo o puntero válido que pone C#.
        if let Some(c) = unsafe { cuantos.as_mut() } {
            *c = encontrados.len();
        }
        Ok(VF_OK)
    })
}

/// Guarda en color la región (`x`, `y`, `ancho`, `alto`) del cuadro actual como PNG en `ruta`. Sirve para
/// cortar plantillas sin que los píxeles salgan de Rust.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn vf_save_region(
    fuente_ptr: *mut Fuente,
    x: i32,
    y: i32,
    ancho: i32,
    alto: i32,
    ruta: *const c_char,
    err: *mut u8,
    err_len: usize,
) -> i32 {
    proteger(err, err_len, || {
        let f = unsafe { fuente(fuente_ptr) }?;
        let ruta = unsafe { texto(ruta, "ruta") }?.ok_or_else(|| argumento("ruta nula"))?;
        if x < 0 || y < 0 || ancho <= 0 || alto <= 0 {
            return Err(argumento(format!("región inválida {x},{y} {ancho}x{alto}")));
        }
        let region = Region { x: x as usize, y: y as usize, ancho: ancho as usize, alto: alto as usize };
        f.guardar_region(region, Path::new(ruta)).map_err(|e| (VF_ERROR, e))?;
        Ok(VF_OK)
    })
}

/// Libera la fuente. Nulo no hace nada.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn vf_close(fuente_ptr: *mut Fuente) -> i32 {
    proteger(std::ptr::null_mut(), 0, || {
        if !fuente_ptr.is_null() {
            // SAFETY: viene de `vf_open` y C# lo cierra una sola vez (SafeHandle).
            drop(unsafe { Box::from_raw(fuente_ptr) });
        }
        Ok(VF_OK)
    })
}

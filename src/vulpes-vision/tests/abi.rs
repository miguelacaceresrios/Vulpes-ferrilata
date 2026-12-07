//! Usa solo las funciones exportadas, como lo hará C#.

mod comun;

use std::ffi::{CStr, CString};
use std::path::{Path, PathBuf};
use std::ptr;

use vulpes_vision::ffi::*;
use vulpes_vision::fuente::Fuente;
use vulpes_vision::imagen::Cuadro;

/// Carpeta temporal propia de cada prueba; se borra al salir.
struct Temporal(PathBuf);

impl Temporal {
    fn nueva(nombre: &str) -> Temporal {
        let dir = std::env::temp_dir().join(format!("vulpes-{nombre}-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&dir);
        std::fs::create_dir_all(&dir).unwrap();
        Temporal(dir)
    }
}

impl Drop for Temporal {
    fn drop(&mut self) {
        let _ = std::fs::remove_dir_all(&self.0);
    }
}

fn c(p: &Path) -> CString {
    CString::new(p.to_str().unwrap()).unwrap()
}

fn mensaje(err: &[u8]) -> String {
    CStr::from_bytes_until_nul(err).unwrap().to_string_lossy().into_owned()
}

/// Prepara una carpeta con mapa.png y otra con los 7 iconos recortados, y abre la fuente.
fn abrir(tmp: &Temporal) -> *mut Fuente {
    let (cuadros, plantillas) = (tmp.0.join("cuadros"), tmp.0.join("plantillas"));
    std::fs::create_dir_all(&cuadros).unwrap();
    std::fs::create_dir_all(&plantillas).unwrap();
    std::fs::copy(comun::capturas().join("mapa.png"), cuadros.join("mapa.png")).unwrap();
    for (n, icono) in comun::iconos() {
        icono.guardar_png(&plantillas.join(format!("{n}.png"))).unwrap();
    }

    let mut f = ptr::null_mut();
    let mut err = [0u8; 256];
    let codigo = unsafe { vf_open(c(&cuadros).as_ptr(), c(&plantillas).as_ptr(), &mut f, err.as_mut_ptr(), err.len()) };
    assert_eq!(codigo, VF_OK, "{}", mensaje(&err));
    assert!(!f.is_null());
    f
}

#[test]
fn criterio_de_salida_por_la_abi() {
    let tmp = Temporal::nueva("abi");
    let f = abrir(&tmp);
    let mut err = [0u8; 256];
    let (mut ancho, mut alto) = (0, 0);
    let codigo = unsafe { vf_capture(f, ptr::null(), &mut ancho, &mut alto, err.as_mut_ptr(), err.len()) };
    assert_eq!(codigo, VF_OK, "{}", mensaje(&err));
    assert_eq!((ancho, alto), (1575, 833));

    comun::exigir_criterio(|centro| {
        let (x, y, w, h) = comun::celda(centro);
        let mut res = [VfResultado { nombre: [0; VF_NOMBRE_MAX], puntaje: 0.0, x: 0, y: 0, escala: 0.0 }; 8];
        let mut cuantos = 0usize;
        let codigo = unsafe {
            vf_match(
                f, x as i32, y as i32, w as i32, h as i32, 1, 24, 58, 2, ptr::null(),
                res.as_mut_ptr(), res.len(), &mut cuantos, err.as_mut_ptr(), err.len(),
            )
        };
        assert_eq!(codigo, VF_OK, "{}", mensaje(&err));
        assert_eq!(cuantos, 7);
        res[..cuantos].iter().map(|r| (r.puntaje, mensaje(&r.nombre))).collect()
    });

    assert_eq!(unsafe { vf_capture(f, ptr::null(), ptr::null_mut(), ptr::null_mut(), err.as_mut_ptr(), err.len()) }, VF_FIN);
    assert_eq!(unsafe { vf_close(f) }, VF_OK);
}

#[test]
fn el_centro_cae_sobre_el_nodo() {
    let tmp = Temporal::nueva("centro");
    let f = abrir(&tmp);
    let mut err = [0u8; 256];
    unsafe { vf_capture(f, ptr::null(), ptr::null_mut(), ptr::null_mut(), err.as_mut_ptr(), err.len()) };
    // Nodo normal en (855, 390): el mejor resultado debe caer a pocos píxeles de su centro.
    let mut res = [VfResultado { nombre: [0; VF_NOMBRE_MAX], puntaje: 0.0, x: 0, y: 0, escala: 0.0 }; 1];
    let mut cuantos = 0usize;
    let codigo = unsafe { vf_match(f, 810, 345, 90, 85, 1, 24, 58, 2, ptr::null(), res.as_mut_ptr(), 1, &mut cuantos, err.as_mut_ptr(), err.len()) };
    assert_eq!(codigo, VF_OK, "{}", mensaje(&err));
    assert_eq!(cuantos, 7, "cuantos cuenta todo aunque la capacidad sea 1");
    assert_eq!(mensaje(&res[0].nombre), "normal");
    let (dx, dy) = (res[0].x - 855, res[0].y - 390);
    println!("centro detectado ({}, {}), desvío ({dx}, {dy}), escala {:.3}", res[0].x, res[0].y, res[0].escala);

    // Con filtro sale solo esa plantilla y con el mismo puntaje que sin filtro.
    let normal = std::ffi::CString::new("normal").unwrap();
    let mut solo = res;
    let codigo = unsafe { vf_match(f, 810, 345, 90, 85, 1, 24, 58, 2, normal.as_ptr(), solo.as_mut_ptr(), 1, &mut cuantos, err.as_mut_ptr(), err.len()) };
    assert_eq!(codigo, VF_OK, "{}", mensaje(&err));
    assert_eq!(cuantos, 1);
    assert_eq!((solo[0].puntaje, solo[0].x, solo[0].y), (res[0].puntaje, res[0].x, res[0].y));
    assert!(dx.abs() <= 15 && dy.abs() <= 15, "desvío ({dx}, {dy})");
    unsafe { vf_close(f) };
}

#[test]
fn guarda_el_cuadro_como_png() {
    let tmp = Temporal::nueva("guardar");
    let f = abrir(&tmp);
    let destino = tmp.0.join("cuadro.png");
    let mut err = [0u8; 256];
    let codigo = unsafe { vf_capture(f, c(&destino).as_ptr(), ptr::null_mut(), ptr::null_mut(), err.as_mut_ptr(), err.len()) };
    assert_eq!(codigo, VF_OK, "{}", mensaje(&err));
    let original = Cuadro::cargar_png(&comun::capturas().join("mapa.png")).unwrap();
    let guardado = Cuadro::cargar_png(&destino).unwrap();
    assert!(original.rgb == guardado.rgb, "el PNG guardado no es idéntico al original");
    unsafe { vf_close(f) };
}

#[test]
fn los_errores_vuelven_como_codigo_y_texto() {
    let tmp = Temporal::nueva("errores");
    let mut err = [0u8; 256];
    let mut f = ptr::null_mut();

    let falta = c(&tmp.0.join("no-existe"));
    let codigo = unsafe { vf_open(falta.as_ptr(), ptr::null(), &mut f, err.as_mut_ptr(), err.len()) };
    assert_eq!(codigo, VF_ERROR);
    assert!(f.is_null());
    assert!(mensaje(&err).contains("no-existe"), "{}", mensaje(&err));

    let codigo = unsafe { vf_open(ptr::null(), ptr::null(), &mut f, err.as_mut_ptr(), err.len()) };
    assert_eq!(codigo, VF_ARGUMENTO);

    let f = abrir(&tmp);
    let codigo = unsafe { vf_match(f, 0, 0, 90, 85, 1, 24, 58, 2, ptr::null(), ptr::null_mut(), 0, ptr::null_mut(), err.as_mut_ptr(), err.len()) };
    assert_eq!(codigo, VF_ERROR, "sin cuadro debe fallar");
    assert!(mensaje(&err).contains("capturar"), "{}", mensaje(&err));

    unsafe { vf_capture(f, ptr::null(), ptr::null_mut(), ptr::null_mut(), err.as_mut_ptr(), err.len()) };
    let codigo = unsafe { vf_match(f, 1500, 800, 90, 85, 1, 24, 58, 2, ptr::null(), ptr::null_mut(), 0, ptr::null_mut(), err.as_mut_ptr(), err.len()) };
    assert_eq!(codigo, VF_ERROR, "región fuera del cuadro");
    let codigo = unsafe { vf_match(f, 0, 0, 90, 85, 1, 58, 24, 2, ptr::null(), ptr::null_mut(), 0, ptr::null_mut(), err.as_mut_ptr(), err.len()) };
    assert_eq!(codigo, VF_ARGUMENTO, "anchos al revés");
    let errata = std::ffi::CString::new("normla").unwrap();
    let codigo = unsafe { vf_match(f, 0, 0, 90, 85, 1, 24, 58, 2, errata.as_ptr(), ptr::null_mut(), 0, ptr::null_mut(), err.as_mut_ptr(), err.len()) };
    assert_eq!(codigo, VF_ERROR, "plantilla inexistente");
    assert!(mensaje(&err).contains("normla"), "{}", mensaje(&err));

    // Un buffer de error diminuto se corta sin romper el UTF-8.
    let mut chico = [0xFFu8; 4];
    let codigo = unsafe { vf_match(ptr::null_mut(), 0, 0, 1, 1, 0, 1, 1, 1, ptr::null(), ptr::null_mut(), 0, ptr::null_mut(), chico.as_mut_ptr(), chico.len()) };
    assert_eq!(codigo, VF_ARGUMENTO);
    assert!(std::str::from_utf8(CStr::from_bytes_until_nul(&chico).unwrap().to_bytes()).is_ok());

    assert_eq!(unsafe { vf_close(f) }, VF_OK);
    assert_eq!(unsafe { vf_close(ptr::null_mut()) }, VF_OK);
}

#[test]
fn una_region_guardada_se_encuentra_a_si_misma() {
    let tmp = Temporal::nueva("region");
    let f = abrir(&tmp);
    let mut err = [0u8; 256];
    unsafe { vf_capture(f, ptr::null(), ptr::null_mut(), ptr::null_mut(), err.as_mut_ptr(), err.len()) };

    let nuevas = tmp.0.join("nuevas");
    std::fs::create_dir_all(&nuevas).unwrap();
    let ruta = nuevas.join("corte.png");
    let codigo = unsafe { vf_save_region(f, 820, 350, 70, 60, c(&ruta).as_ptr(), err.as_mut_ptr(), err.len()) };
    assert_eq!(codigo, VF_OK, "{}", mensaje(&err));

    // Mismos píxeles que el cuadro, en color.
    let corte = Cuadro::cargar_png(&ruta).unwrap();
    let mapa = Cuadro::cargar_png(&comun::capturas().join("mapa.png")).unwrap();
    assert_eq!((corte.gris.ancho, corte.gris.alto), (70, 60));
    for y in 0..60 {
        let fila = ((350 + y) * mapa.gris.ancho + 820) * 3;
        assert_eq!(&corte.rgb[y * 210..(y + 1) * 210], &mapa.rgb[fila..fila + 210]);
    }

    let fuera = unsafe { vf_save_region(f, 1550, 800, 70, 60, c(&ruta).as_ptr(), err.as_mut_ptr(), err.len()) };
    assert_eq!(fuera, VF_ERROR, "región fuera del cuadro");
    let nula = unsafe { vf_save_region(f, 0, 0, 70, 60, ptr::null(), err.as_mut_ptr(), err.len()) };
    assert_eq!(nula, VF_ARGUMENTO);
    assert_eq!(unsafe { vf_close(f) }, VF_OK);
}

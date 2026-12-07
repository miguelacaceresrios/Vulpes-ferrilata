![Vulpes ferrilata: Mirror Dungeon en piloto automático](assets/banner.png)
# Vulpes ferrilata

Sistema ligero para Windows que completa una run de Mirror Dungeon en Limbus Company. Mira la pantalla, decide y, cuando no está seguro, pregunta.

> En desarrollo: todavía no hay una versión para usar. Lo de abajo es lo previsto.

## Requisitos

- Windows 10 (2004) o superior
- Limbus Company en inglés, en pantalla 16:9

## Usar

1. Descarga la última versión y descomprímela.
2. Abre Limbus Company con tu equipo ya armado.
3. Prueba sin tocar el juego: `vulpes run --dry`
4. Corre una run: `vulpes run`

| Tecla | Acción |
|---|---|
| F8 | Parar |
| F10 | Pausar o reanudar |

Si cambias de ventana, se pausa solo.

## Actualizar

`vulpes update` baja la última versión y conserva tu configuración.

## Si el juego cambió

1. Guarda capturas nuevas en `packs/limbus/capturas/`.
2. `vulpes check` dice qué dejó de reconocer.
3. `vulpes fix <nombre>` permite recortarlo de nuevo.

## Aviso

Proyecto personal de investigación, sin relación con Project Moon. Automatizar el juego puede causar la suspensión de la cuenta.

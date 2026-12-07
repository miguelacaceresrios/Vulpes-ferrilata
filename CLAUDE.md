# Vulpes ferrilata: contexto del proyecto

Sistema ligero para Windows que completa solo una run de **Mirror Dungeon** (Limbus Company, modo fácil), pide ayuda cuando duda y se actualiza fácil cuando el juego cambia.

- **Uso:** investigación personal de Miguel. Su equipo lo prueba de vez en cuando.
- **Repo:** https://github.com/miguelacaceresrios/Vulpes-ferrilata (rama `master`)
- **Estado:** diseño cerrado en lo esencial, sin código. La siguiente tarea es la fase 1.

## 1. Cómo trabajar

- Responde en español, directo. Miguel es ingeniero con 14 años de experiencia y estricto con los resultados: mide antes de afirmar y di qué no probaste.
- **Commits, PR e issues sin atribución, coautoría ni firma de Claude.** El único autor es Miguel.
- Haz commit o push solo cuando lo pida.
- Entrega el código por partes, un bloque a la vez.
- Al cerrar cada fase, muestra el resultado de su criterio de salida y espera confirmación.
- Documentación mínima: un solo `README.md`. Comentarios solo donde el porqué no sea obvio.
- Antes de añadir una dependencia, justifica por qué y cuánto pesa.
- No inventes coordenadas, plantillas ni pantallas que no estén en las capturas. Si falta algo, pídelo.

## 2. Alcance

**Incluye:** una run completa, desde el menú con el equipo ya armado hasta derrotar al jefe final.

**No incluye por ahora:** abrir el juego, hacer diarias, encadenar runs, comprar, cambiar personajes, estrategia de combate. Encadenar runs además sube el riesgo de baneo.

**Límites fijos:**
- Solo ve la pantalla y simula teclado y mouse. Nunca lee memoria, inyecta código, modifica archivos ni intercepta la red del juego.
- No se implementa evasión de detección.
- Nunca gasta moneda o recursos ni confirma compras sin preguntar.

## 3. Cómo funciona una run

Normalmente son 5 pisos (`total_floors = 5`, configurable). El conteo es una guía: **el final se confirma por pantalla**. Si termina antes o después, se registra. Si no se puede confirmar, pide ayuda.

| Paso | Qué hace |
|---|---|
| Paquete | Elige 1 de 3 arrastrándolo hacia abajo **con el mouse**: unos 300 px en 3 s en la pantalla original, expresado como proporción de la altura. Prefiere paisajes a figuras de jefes; si duda, el primero. Registra la elección y el jefe que salió |
| Mapa | Rueda abajo para ver todo. Lee nodos y conexiones, calcula la ruta **completa**. Se mueve con `W/A/S/D` y entra con `ENTER` |
| Combate | `ENTER` en la selección de personajes, sin cambiarlos. En cada turno propio: `P` y luego `ENTER` |
| Recompensa normal | Elige un regalo y cierra (los nodos con caja encima la dan) |
| Tienda | `Leave` con el mouse y confirmar. No compra. Es siempre el penúltimo nodo |
| Jefe de piso | Último nodo. Al ganar, elige regalo + desventaja: prefiere vida, defensa o daño enemigo; evita lo que altere las mecánicas |
| Fin | Para al derrotar al jefe final, **sin reclamar** (configurable) |

### Nodos y prioridad

| Nodo | Seña visual | Preferencia |
|---|---|---|
| `normal` | Espada, número 75 | 1 |
| `mediano` | Criatura con cuernos, 100, a veces caja | 2 |
| `dificil` | Anillo WARNING amarillo, 120, caja | 3 |
| `trivia` | Signo de pregunta | 4, evitar si se puede |
| `jefe_opcional` | Anillo WARNING amarillo, 150, caja, emblema detallado | Evitar, último recurso |
| `tienda` | Caja con tres círculos | Obligatorio |
| `jefe_final` | Anillo rojo WARNING y triángulo | Obligatorio |

Los números son del piso 5 del ejemplo: sirven de pista, no de regla.

**En el mapa de ejemplo hay 12 rutas y todas pasan por una trivia o por el jefe opcional.** Por eso resolver trivias no es opcional y la ruta se calcula como camino de menor costo en el grafo, no nodo a nodo. Pesos en `pack.toml`.

### Estados que debe reconocer

`menu`, `seleccion_paquete`, `mapa`, `panel_nodo`, `seleccion_personajes`, `turno_jugador`, `combate_en_curso`, `recompensa`, `recompensa_jefe`, `trivia`, `tienda`, `tienda_confirmar`, `victoria`, `derrota`, `dungeon_completada`, `desconocido`.

En `derrota`: parar y avisar.

## 4. Stack

| Parte | Lenguaje | Con qué |
|---|---|---|
| Estados, rutas, reglas | C# | .NET 10, Native AOT |
| Interfaz | C# | Avalonia |
| Teclado, mouse, foco, hotkeys | C# | Win32: `SendInput` con scan codes, `RegisterHotKey` |
| Config, memoria, registro | C# | TOML + JSON |
| Captura y visión | Rust | `windows-capture` y comparador propio, sin OpenCV |

**Por qué:** evita OpenCV, que es lo más pesado. Meta estimada, sin medir: 30-50 MB en total, sin instalar .NET.

**Plan B:** si el comparador de Rust no cumple la fase 1, todo en C# con OpenCvSharp.

Verificado: Tomlyn 2.11.1 con generación de código publica en AOT sin advertencias (+839 KB). Por verificar: Avalonia.

### Estructura

```
Vulpes-ferrilata/
├── src/Vulpes/          # C#: motor, interfaz, control
├── src/vulpes-vision/   # Rust: DLL de captura y visión
├── tests/
├── packs/limbus/        # lo que cambia con cada parche
│   ├── pack.toml        # estados, pesos, teclas, umbrales
│   ├── templates/       # iconos y botones
│   └── capturas/        # pantallas reales para probar
├── tools/referencia/    # prueba en Python que Rust debe igualar
├── local/               # config, logs y reglas de cada PC (fuera de git)
├── CLAUDE.md
└── README.md
```

Un cambio visual del juego se arregla en `packs/`, sin tocar código. Un cambio de mecánica sí requiere código.

### Frontera C# / Rust

Cinco funciones, ABI C, código de retorno entero (0 = bien) y buffer para el texto del error:

| Función | Hace |
|---|---|
| `vf_open` | Abre una fuente: la ventana del juego, **una carpeta de capturas** o un PNG suelto |
| `vf_capture` | Toma un cuadro, lo normaliza y opcionalmente lo guarda como PNG |
| `vf_match` | Busca plantillas en una región, todas o una por nombre; devuelve nombre, puntaje, x, y, escala |
| `vf_save_region` | Guarda una región del cuadro como PNG en color: así se cortan plantillas sin Python |
| `vf_close` | Libera la fuente |

- Los píxeles se quedan en Rust. Para mostrar o guardar una imagen, C# usa el PNG de `vf_capture`.
- Cada función exportada va dentro de `catch_unwind`. **No usar `panic = "abort"`**: lo anularía.
- Quien reserva memoria la libera; los buffers de resultados los pone C#.
- En C#, `LibraryImport` y `SafeHandle`.
- La fuente por carpeta permite probar todo sin abrir el juego.

## 5. Visión: lo ya medido

Prueba sobre una sola captura de mapa, con los iconos ampliados del PDF y los nodos ubicados a mano. Se reproduce con `tools/referencia/clasificar_nodos.py`.

- **Un umbral global no sirve:** el jefe opcional da 0.53 y el ruido 0.52; el jefe final, 0.34 contra 0.33.
- **Clasificar cada celda entre las 7 clases acierta 12 de 13.** En los 12 aciertos, la ventaja sobre la segunda clase fue de al menos 0.12.
- El fallo es `jefe_final`. Se resuelve por posición: es el último nodo.

Método: máximo de los canales BGR → recorte de celda de 90×85 px → normalización min-max → correlación normalizada de media cero, probando anchos de plantilla de 24 a 58 px.

**Para producción:**
- Capturar el área cliente de la ventana y escalar a 1920×1080. Solo pantallas 16:9 y juego en inglés.
- Plantillas recortadas a la escala real del mapa; las del PDF están ampliadas y son provisionales.
- Los nodos alcanzables brillan más que el resto: probar ambas variantes.
- Falta localizar nodos y conexiones automáticamente. En el ejemplo forman una rejilla regular, pero es un solo mapa.

## 6. Control y seguridad

- **F8** para de inmediato, **F10** pausa y reanuda. No usar ESC (puede chocar con el juego) ni F12 (captura de Steam).
- Antes de **cada** entrada, verificar que Limbus es la ventana activa. Si no, pausa.
- Las pantallas con `gasto = true` en el pack (hoy `extraccion`) bloquean toda entrada, también si solo se parecen (a 0.15 del umbral). Sin el tamaño del pack no se puede comprobar, y tampoco se envía nada.
- Una pantalla cuenta como actual solo si se repite durante 300 ms (estabilizador): las transiciones dan cuadros sueltos.
- Al parar o pausar, soltar toda tecla o botón presionado, incluso a mitad del arrastre.
- **Confirmar cada acción por cambio de estado, no de píxeles:** las animaciones cambian la pantalla siempre.
- Anti-bucle: tras 5 intentos sin progreso (configurable), guardar el error y pedir ayuda.
- Si el juego corre como administrador, Windows bloquea las entradas de un proceso sin ese permiso: detectarlo y avisar.
- Por verificar: si repetir `P` alterna o deshace la selección. Hasta saberlo, no repetir `P` a ciegas.

**Modos:** `dry` (solo detecta), `supervised` (para ante cualquier duda), `automatic` (usa reglas aprendidas).

### Pedir ayuda y aprender

1. Detener acciones y pasar a NECESITA AYUDA.
2. Guardar captura, estado, plantillas coincidentes y acción intentada.
3. Explicar qué ve y preguntar: ENTER, clic en un punto, cerrar, reintentar detección u otra acción.
4. Al responder, el foco deja el juego: es normal, no un error. Esperar a que vuelva antes de actuar.
5. Guardar la respuesta como regla candidata.

- Una regla se aplica sola tras **2 confirmaciones**, y nunca en pantallas de compra o gasto.
- Se quedan en `local/`. Miguel decide cuáles pasan al pack.
- Archivos: `local/logs/learned_decisions.json`, `local/logs/errors.json`, `local/logs/screenshots/`.

`learned_decisions.json`: `package_choices`, `node_preferences`, `unknown_states`, `successful_actions`, `failed_actions`, `user_corrections`.

`errors.json`, lista de: `timestamp`, `state`, `screenshot_path`, `matched_templates`, `attempted_action`, `error_type`, `user_solution`, `future_rule`.

## 7. Interfaz

1. **Franja** durante la run: estado, piso (3/5), pantalla detectada, última acción, intentos (1/5) y mensaje de ayuda.
2. **Taller:** ver la captura con detecciones, recortar un icono, nombrarlo, probarlo y guardarlo.

| Color | Estado |
|---|---|
| Verde | ACTIVADO |
| Amarillo | EN PAUSA |
| Rojo | DETENIDO |
| Naranja | NECESITA AYUDA |
| Azul | CALIBRANDO |

- **Minimalista, cómoda, de tonos rosa suaves.** Esquinas suaves de 6 a 10 px. **Nada de pastillas, chips ni puntitos tipo "· online".** Sin ilustraciones: solo color, tipografía y espacio.
- El estado nunca va solo en el color: siempre lleva la palabra.
- La franja no roba foco (`WS_EX_NOACTIVATE`) ni sale en la captura (`WDA_EXCLUDEFROMCAPTURE`).

## 8. Comandos previstos

| Comando | Hace |
|---|---|
| `vulpes run` | Corre una run (`--dry`, `--supervised`) |
| `vulpes check` | Prueba las plantillas contra las capturas y dice cuáles fallan; corta antes las que falten |
| `vulpes plantillas` | Vuelve a cortar todas las plantillas desde sus capturas |
| `vulpes previo` | Revisa pack, teclas, ventana, tamaño, captura, pantalla actual e IME antes de una run, sin tocar el juego |
| `vulpes capturar` | Con F9 guarda la pantalla del juego como captura del pack (`--como PANTALLA`, `--ahora`). Para juntar las que faltan jugando a mano |
| `vulpes fix <nombre>` | Ajusta el recorte en `pack.toml`, corta la plantilla y la prueba. Por ahora en consola; el taller gráfico es de la fase 5 |
| `vulpes update` | Baja la última versión sin tocar `local/` |

## 9. Fases

| Fase | Entrega | Criterio de salida |
|---|---|---|
| **1. Visión** | DLL de Rust con fuente por carpeta, comparador y prueba | Los mismos 12 de 13 nodos, con ventaja mínima de 0.10 en cada acierto |
| **2. Base** | Captura en vivo, `check`, `fix`, `run --dry` | Identifica en vivo las pantallas que tengan captura, sin enviar entradas |
| **3. Mapa** | Detección de nodos y conexiones, ruta | Reconstruye el mapa de ejemplo y elige una ruta de costo mínimo |
| **4. Run** | Control, combate, recompensas, tienda, seguridad | Un piso completo supervisado; luego una run |
| **5. Memoria e interfaz** | Reglas, franja, taller completo | Una pregunta respondida dos veces no se repite |
| **6. Distribución** | GitHub Actions, Releases, `update` | Otro PC lo abre y actualiza sin instalar nada |

F8, F10 y la verificación de ventana activa van **antes** de enviar la primera entrada en la fase 4.

## 10. Material y pendientes

**Hay** en `packs/limbus/capturas/`: selección de paquete, mapa, panel de nodo, personajes, turno de combate, tienda, recompensa de jefe y 7 iconos de nodo. Son recortes de tamaños distintos; `tienda.png` tiene un overlay de Discord.

**Faltan capturas** (PNG, ventana completa, misma resolución, sin overlays):
- [ ] Menú e inicio de run
- [ ] Recompensa normal
- [ ] Trivia, varias
- [ ] Confirmación de la tienda
- [ ] Combate en curso, victoria y derrota
- [ ] Dungeon completada
- [ ] Más mapas de otros pisos

Lo que no tenga captura se trata como `desconocido` y pide ayuda.

**Faltan decisiones de Miguel** (lo propuesto rige hasta que diga otra cosa):
- [ ] Qué desventajas acepta. El ejemplo mezcla vida con *Base*, *Final* y *Clash Power*, y existe *Refuse Gift*. Propuesto: preguntar
- [ ] Parar al matar al jefe o tras reclamar. Propuesto: sin reclamar
- [ ] Cómo actualiza el equipo. Con el repo privado, las Releases exigen acceso de GitHub. Propuesto: invitarlos como colaboradores y descargar a mano hasta la fase 6

**Riesgos:**
- En 2023 Project Moon anunció suspensiones por usar macros. Propuesto: cuenta secundaria.
- Las plantillas y capturas son arte del juego. Propuesto: repo privado.

## Primera tarea

Fase 1. Lee este archivo, corre `tools/referencia/clasificar_nodos.py`, propón en pocas líneas el diseño de `vulpes-vision` y espera confirmación antes de escribir código.

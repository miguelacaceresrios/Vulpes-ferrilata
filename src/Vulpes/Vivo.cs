using System.Diagnostics;
using Vulpes.Control;
using Vulpes.Pack;
using Vulpes.Vision;

namespace Vulpes;

/// <summary>Comandos que miran el juego en vivo. Ninguno envía teclas ni clics.</summary>
internal static class Vivo
{
    /// <summary>
    /// vulpes capturar [--como PANTALLA] [--ahora]: con F9 guarda la ventana del juego como captura del pack.
    /// Pensado para jugar a mano e ir juntando las pantallas que faltan. F8 termina.
    /// </summary>
    public static int Capturar(Pack.Pack pack, List<string> args)
    {
        string? como = Opcion(args, "--como");
        bool ahora = args.Remove("--ahora");
        if (args.Count > 0)
            throw new ArgumentException($"opción desconocida: {args[0]}");
        if (como is not null && como.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException($"\"{como}\" no sirve como nombre de archivo");

        var identificador = new Identificador(pack);
        using var fuente = Fuente.Ventana(pack.Config.Juego.TituloVentana, pack.Plantillas);
        if (ahora)
            return Guardar(pack, fuente, identificador, como) ? 0 : 1;

        using var pedido = new AutoResetEvent(false);
        using var teclas = new Teclas(conCaptura: true);
        teclas.AlCapturar += () => pedido.Set();
        teclas.AlParar += () => pedido.Set();
        Console.WriteLine($"F9 captura{(como is null ? " (el nombre sale de la pantalla reconocida)" : $" como {como}")}, F8 termina.");

        int guardadas = 0;
        while (true)
        {
            pedido.WaitOne();
            if (teclas.Detenido)
                break;
            if (Guardar(pack, fuente, identificador, como))
                guardadas++;
        }
        Console.WriteLine($"{guardadas} captura(s) guardada(s). Corre vulpes check para ver la cobertura.");
        return 0;
    }

    /// <summary>Toma un cuadro y lo guarda donde corresponda. Devuelve si quedó como captura útil del pack.</summary>
    private static bool Guardar(Pack.Pack pack, Fuente fuente, Identificador identificador, string? como)
    {
        var (ancho, alto) = fuente.Capturar() ?? throw new UnreachableException("una ventana no se acaba");
        string sello = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
        string sinClasificar = Path.Combine(pack.Capturas, "sin_clasificar");

        if (!pack.EsDelTamano(ancho, alto))
        {
            // Se guarda igual como evidencia, pero fuera de capturas/: check solo mira la carpeta de arriba.
            string ruta = Path.Combine(sinClasificar, $"{sello}_{ancho}x{alto}.png");
            Directory.CreateDirectory(sinClasificar);
            fuente.GuardarRegion(new Region(0, 0, ancho, alto), ruta);
            Win32.MessageBeep(Win32.SonidoAviso);
            Console.WriteLine($"  aviso: la ventana mide {ancho}x{alto}, el pack espera {pack.Config.Juego.Ancho}x{pack.Config.Juego.Alto} -> {ruta}");
            return false;
        }

        var id = identificador.Identificar(fuente);
        string? nombre = como ?? id.Ganadora;
        string destino = nombre is null
            ? Path.Combine(sinClasificar, $"desconocido_{sello}.png")
            : Path.Combine(pack.Capturas, SiguienteLibre(pack.Capturas, nombre));
        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
        fuente.GuardarRegion(new Region(0, 0, ancho, alto), destino);
        Win32.MessageBeep(nombre is null ? Win32.SonidoAviso : Win32.SonidoOk);

        string visto = id.Ganadora is null ? "no la reconozco" : $"reconozco {id.Ganadora} ({id.Puntajes[0].Valor:0.000})";
        string aviso = como is not null && id.Ganadora is not null && id.Ganadora != como ? $"  ojo: dijiste {como} pero parece {id.Ganadora}" : "";
        Console.WriteLine($"  {Path.GetFileName(destino),-32} {visto}{aviso}");
        return nombre is not null;
    }

    /// <summary>"trivia_2.png", "trivia_3.png"…: nunca pisa una captura; la 1 se reserva para cortar plantillas.</summary>
    private static string SiguienteLibre(string carpeta, string nombre)
    {
        for (int n = 2; ; n++)
        {
            string archivo = $"{nombre}_{n}.png";
            if (!File.Exists(Path.Combine(carpeta, archivo)))
                return archivo;
        }
    }

    /// <summary>
    /// vulpes previo: revisa lo que hace fallar una run antes de empezarla. Las ideas de la lista manual vienen
    /// de lo que otros asistentes de Limbus piden configurar.
    /// </summary>
    public static int Previo(string carpetaPack)
    {
        int fallas = 0, avisos = 0;
        void Ok(string t) => Console.WriteLine($"  OK    {t}");
        void Aviso(string t) { avisos++; Console.WriteLine($"  AVISO {t}"); }
        void Falla(string t) { fallas++; Console.WriteLine($"  FALLA {t}"); }

        Pack.Pack? pack = null;
        try
        {
            pack = Pack.Pack.Cargar(carpetaPack);
            Ok($"pack válido: {pack.Config.Pantalla.Count} pantallas, {pack.TodasLasPlantillas.Count()} plantillas");
            var cortadas = Cortador.Cortar(pack);
            Ok(cortadas.Count == 0 ? "plantillas al día" : $"plantillas recortadas ahora: {string.Join(", ", cortadas)}");
        }
        catch (Exception e) when (e is InvalidDataException or VisionException or IOException)
        {
            Falla($"pack: {e.Message}");
        }

        try
        {
            using var teclas = new Teclas(conCaptura: true);
            Ok("F8, F9 y F10 libres para Vulpes");
        }
        catch (InvalidOperationException e)
        {
            Falla(e.Message);
        }

        string titulo = pack?.Config.Juego.TituloVentana ?? "LimbusCompany";
        var juego = Juego.Encontrar(titulo);
        if (juego is null)
        {
            Falla($"no encuentro la ventana \"{titulo}\": abre el juego");
        }
        else
        {
            Ok($"ventana \"{titulo}\" encontrada");
            if (juego.ElevacionIncompatible)
                Falla("el juego corre como administrador y Vulpes no: Windows bloquearía las entradas");
            else
                Ok("permisos compatibles");

            if (juego.Minimizada)
                Falla("el juego está minimizado: no se puede capturar");
            else if (pack is not null)
            {
                var (ancho, alto) = juego.AreaCliente;
                if (pack.EsDelTamano(ancho, alto))
                    Ok($"área de juego {ancho}x{alto}");
                else
                    Falla($"área de juego {ancho}x{alto}, el pack espera {pack.Config.Juego.Ancho}x{pack.Config.Juego.Alto}. Ajusta la resolución en el juego");

                try
                {
                    var reloj = Stopwatch.StartNew();
                    using var fuente = Fuente.Ventana(titulo, pack.Plantillas);
                    var (w, h) = fuente.Capturar() ?? throw new UnreachableException();
                    Ok($"captura en vivo: {w}x{h} en {reloj.ElapsedMilliseconds} ms");
                    if (pack.EsDelTamano(w, h))
                    {
                        var identificador = new Identificador(pack);
                        var id = identificador.Identificar(fuente);
                        if (identificador.GastoCercano(id) is string gasto)
                            Aviso($"pantalla actual: {gasto}, de gasto. Vulpes no enviará nada aquí; sal de ella antes de la run");
                        else
                            Ok($"pantalla actual: {id.Nombre}");
                    }
                }
                catch (VisionException e)
                {
                    Falla($"captura en vivo: {e.Message}");
                }
            }

            ushort idioma = juego.IdiomaTeclado;
            int primario = idioma & 0x3FF;
            // Chino, japonés y coreano usan IME: puede tragarse P y ENTER aunque se envíen por scan code.
            if (primario is 0x04 or 0x11 or 0x12)
                Aviso($"teclado del juego con IME (idioma 0x{idioma:X4}): cambia a inglés antes de la run");
            else
                Ok($"teclado del juego: idioma 0x{idioma:X4}, sin IME");
        }

        Console.WriteLine("""

              Revisa a mano (no se puede leer sin tocar el juego):
                - Juego en inglés, en ventana, 1920x1080
                - FPS normal y de combate en 60; posprocesado desactivado
                - HDR y luz nocturna de Windows apagados: cambian los colores que se comparan
                - Sin overlays encima del juego (Discord, Steam, grabadores)
              """);
        Console.WriteLine(fallas == 0 ? $"listo para correr ({avisos} aviso(s))" : $"{fallas} falla(s), {avisos} aviso(s): no conviene correr así");
        return fallas == 0 ? 0 : 1;
    }

    private static string? Opcion(List<string> args, string nombre)
    {
        int i = args.IndexOf(nombre);
        if (i < 0)
            return null;
        if (i + 1 >= args.Count)
            throw new ArgumentException($"{nombre} necesita un valor");
        string valor = args[i + 1];
        args.RemoveRange(i, 2);
        return valor;
    }
}

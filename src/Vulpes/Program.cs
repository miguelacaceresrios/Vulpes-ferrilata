using System.Diagnostics;
using Vulpes.Control;
using Vulpes.Pack;
using Vulpes.Vision;

namespace Vulpes;

internal static class Program
{
    private static readonly string CarpetaCapturas = Path.Combine("local", "logs", "screenshots");
    private static readonly string PackPorDefecto = Path.Combine("packs", "limbus");

    private static int Main(string[] args)
    {
        // Sin esto, con escalado de Windows distinto de 100 % las coordenadas de pantalla saldrían virtualizadas.
        Win32.SetProcessDpiAwarenessContext(-4); // PER_MONITOR_AWARE_V2
        // Sin esto, las tildes salen rotas en consolas con otra página de códigos (Git Bash, cmd antiguo).
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        try
        {
            return args switch
            {
                ["run", "--dry", .. var resto] => RunDry(resto),
                ["check", .. var resto] => Check(resto),
                ["plantillas", .. var resto] => Taller.Plantillas(Pack.Pack.Cargar(CarpetaPack(resto.ToList()))),
                ["fix", .. var resto] => FixConPack(resto.ToList()),
                ["capturar", .. var resto] => CapturarConPack(resto.ToList()),
                ["previo", .. var resto] => Vivo.Previo(CarpetaPack(resto.ToList())),
                ["paso", .. var resto] => Paso(resto),
                _ => Uso(),
            };
        }
        catch (InvalidDataException e)
        {
            Console.Error.WriteLine($"pack inválido: {e.Message}");
            return 2;
        }
        catch (VisionException e)
        {
            Console.Error.WriteLine($"error de visión ({e.Codigo}): {e.Message}");
            return 2;
        }
        catch (EntradaCancelada e)
        {
            Console.Error.WriteLine($"no se envió nada más: {e.Message}");
            return 3;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException)
        {
            Console.Error.WriteLine($"error: {e.Message}");
            return 2;
        }
    }

    private static int Uso()
    {
        Console.Error.WriteLine("""
            uso:
              vulpes run --dry [--cuadros N]
              vulpes check
              vulpes previo             (revisa todo antes de una run, sin tocar el juego)
              vulpes capturar [--como PANTALLA] [--ahora]   (F9 guarda la pantalla, F8 termina)
              vulpes plantillas         (vuelve a cortar todas)
              vulpes fix NOMBRE [--recorte X Y ANCHO ALTO] [--captura ARCHIVO] [--pantalla PANTALLA]
              opciones de check, plantillas y fix: --pack CARPETA (packs/limbus)
              vulpes paso ver
              vulpes paso clic X Y      (píxeles de la captura)
              vulpes paso tecla W|A|S|D|P
              vulpes paso tecla ENTER --permitir-enter
              opciones de paso: --espera S (segundos para que Limbus se active, 60)  --despues MS (1500)
            """);
        return 1;
    }

    /// <summary>Solo mira: captura cuadros en vivo e identifica la pantalla, sin enviar ninguna entrada.</summary>
    private static int RunDry(string[] resto)
    {
        int cuadros = resto is ["--cuadros", var n] && int.TryParse(n, out int v) && v > 0 ? v : 10;
        var pack = CargarPack([]);
        var identificador = new Identificador(pack);
        string titulo = pack.Config.Juego.TituloVentana;
        Directory.CreateDirectory(CarpetaCapturas);

        var reloj = Stopwatch.StartNew();
        using var fuente = Fuente.Ventana(titulo, pack.Plantillas);
        Console.WriteLine($"ventana \"{titulo}\" abierta en {reloj.ElapsedMilliseconds} ms");
        var total = Stopwatch.StartNew();
        var estabilizador = new Estabilizador(TimeSpan.FromMilliseconds(300));

        for (int i = 0; i < cuadros; i++)
        {
            reloj.Restart();
            string? png = i == 0 ? Path.Combine(CarpetaCapturas, $"dry_{DateTime.Now:yyyyMMdd_HHmmss}.png") : null;
            var (ancho, alto) = fuente.Capturar(png) ?? throw new UnreachableException("una ventana no se acaba");
            if (ancho != pack.Config.Juego.Ancho || alto != pack.Config.Juego.Alto)
            {
                Console.WriteLine($"cuadro {i}: {ancho}x{alto}, el pack espera {pack.Config.Juego.Ancho}x{pack.Config.Juego.Alto}: no se identifica");
                continue;
            }
            var id = identificador.Identificar(fuente);
            Console.WriteLine($"cuadro {i}: {id.Nombre,-12} {Resumen(id)}  ({reloj.ElapsedMilliseconds} ms){(png is null ? "" : $" -> {png}")}");
            if (estabilizador.Observar(id.Nombre, total.Elapsed) is string estable)
                Console.WriteLine($"  >> pantalla estable: {estable} ({total.ElapsedMilliseconds} ms)");
        }
        return 0;
    }

    /// <summary>Identifica cada captura del pack y compara con la pantalla que indica su nombre.</summary>
    private static int Check(string[] resto)
    {
        var pack = CargarPack(resto);
        var identificador = new Identificador(pack);

        // Fuente.Carpeta recorre los PNG en orden de nombre, igual que este listado.
        var archivos = Directory.GetFiles(pack.Capturas, "*.png").Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();
        using var fuente = Fuente.Carpeta(pack.Capturas, pack.Plantillas);
        int fallos = 0;
        var validas = new List<string>();
        var omitidas = new List<string>();
        var tamanos = new Dictionary<string, string>();
        foreach (string? archivo in archivos)
        {
            var (ancho, alto) = fuente.Capturar() ?? throw new InvalidOperationException("la carpeta cambió durante check");
            if (!pack.EsDelTamano(ancho, alto))
            {
                omitidas.Add(archivo!);
                tamanos[archivo!] = $"{ancho}x{alto}";
                continue;
            }
            validas.Add(archivo!);
            var reloj = Stopwatch.StartNew();
            var id = identificador.Identificar(fuente);
            reloj.Stop();
            string? esperada = identificador.Esperada(archivo!);
            string marca = esperada is null ? " ? " : id.Nombre == esperada ? "OK " : "MAL";
            if (marca == "MAL") fallos++;
            Console.WriteLine($"  {marca} {archivo,-26} -> {id.Nombre,-12} {Resumen(id)}  ({reloj.ElapsedMilliseconds} ms){(esperada is null ? "  (sin etiqueta)" : "")}");
        }
        if (omitidas.Count > 0)
            Console.WriteLine($"\n  se omiten {omitidas.Count} por no medir {pack.Config.Juego.Ancho}x{pack.Config.Juego.Alto}: {string.Join(", ", omitidas.Select(o => $"{o} ({tamanos[o]})"))}");
        Console.WriteLine($"\n{validas.Count} capturas revisadas, {fallos} con fallo");
        ImprimirCobertura(pack, validas, omitidas);
        return fallos == 0 ? 0 : 1;
    }

    private static void ImprimirCobertura(Pack.Pack pack, List<string> capturas, List<string> otroTamano)
    {
        var filas = Cobertura.Calcular(pack, capturas, otroTamano);
        Console.WriteLine("\ncobertura:");
        foreach (var f in filas)
        {
            string texto = f.Nivel switch
            {
                Nivel.Cubierta => $"cubierta: {f.Plantillas} plantilla(s), {f.Pruebas} captura(s) de prueba",
                Nivel.SoloOrigen => $"sin prueba: solo la captura de donde sale la plantilla. Agrega {f.Estado}_2.png",
                Nivel.SinPantalla => $"hay {f.Capturas} captura(s) pero no está en el pack: vulpes fix NOMBRE --pantalla {f.Estado} ...",
                Nivel.OtroTamano => $"solo hay un recorte de otro tamaño: rehazlo a ventana completa con vulpes capturar --como {f.Estado}",
                _ => "falta captura",
            };
            string marca = f.Nivel switch { Nivel.Cubierta => "OK ", Nivel.SinCaptura => " - ", _ => " ~ " };
            Console.WriteLine($"  {marca} {f.Estado,-21} {texto}");
        }
        int esperados = pack.Config.Estados.Count;
        int cubiertos = filas.Count(f => f.Nivel == Nivel.Cubierta && pack.Config.Estados.Contains(f.Estado));
        if (esperados > 0)
            Console.WriteLine($"\n{cubiertos} de {esperados} estados de la run cubiertos; lo que falte se trata como desconocido y pide ayuda");
    }

    /// <summary>Carga el pack (--pack CARPETA o packs/limbus) y corta las plantillas que falten o estén viejas.</summary>
    private static Pack.Pack CargarPack(string[] resto)
    {
        var pack = Pack.Pack.Cargar(CarpetaPack(resto.ToList()));
        var cortadas = Cortador.Cortar(pack);
        if (cortadas.Count > 0)
            Console.WriteLine($"plantillas cortadas: {string.Join(", ", cortadas)}\n");
        return pack;
    }

    private static int CapturarConPack(List<string> opciones)
    {
        var pack = CargarPack([.. opciones]);
        CarpetaPack(opciones);
        return Vivo.Capturar(pack, opciones);
    }

    private static int FixConPack(List<string> opciones)
    {
        string carpeta = CarpetaPack(opciones);
        return Taller.Fix(carpeta, opciones);
    }

    private static string CarpetaPack(List<string> opciones)
    {
        int i = opciones.IndexOf("--pack");
        if (i < 0)
            return PackPorDefecto;
        if (i + 1 >= opciones.Count)
            throw new ArgumentException("--pack necesita una carpeta");
        string carpeta = opciones[i + 1];
        opciones.RemoveRange(i, 2);
        return carpeta;
    }

    private static string Resumen(Identificacion id) =>
        string.Join("  ", id.Puntajes.Select(p => $"{p.Pantalla} {p.Valor:0.000}{(p.Supera ? "" : "<" + p.Umbral.ToString("0.00"))}"));

    /// <summary>
    /// Una sola acción supervisada: espera a que Limbus esté activo, la envía, espera y captura el resultado.
    /// F8 la cancela y F10 la pausa en cualquier momento.
    /// </summary>
    private static int Paso(string[] resto)
    {
        var opciones = resto.ToList();
        int espera = Opcion(opciones, "--espera", 60);
        int despues = Opcion(opciones, "--despues", 1500);
        // ENTER confirma diálogos, incluidos los de compra: solo con permiso explícito para esa pantalla.
        bool permitirEnter = opciones.Remove("--permitir-enter");

        var pack = CargarPack([]);
        var identificador = new Identificador(pack);
        string titulo = pack.Config.Juego.TituloVentana;
        Directory.CreateDirectory(CarpetaCapturas);
        using var fuente = Fuente.Ventana(titulo, pack.Plantillas);

        if (opciones is not ["ver"])
        {
            if (opciones is ["tecla", var t] && t.Equals("ENTER", StringComparison.OrdinalIgnoreCase) && !permitirEnter)
                throw new ArgumentException("ENTER necesita --permitir-enter: mira antes la pantalla, puede confirmar una compra");

            // Primero, sin preparar ninguna entrada: si ya es una pantalla de gasto, ni se espera al foco.
            var (anchoInicial, altoInicial) = fuente.Capturar() ?? throw new UnreachableException("una ventana no se acaba");
            ComprobarQueNoEsGasto(pack, identificador, fuente, anchoInicial, altoInicial);

            var juego = Juego.Buscar(titulo);
            using var teclas = new Teclas();
            var entrada = new Entrada(juego, teclas);
            Console.WriteLine($"esperando hasta {espera} s a que Limbus sea la ventana activa (F8 para, F10 pausa)...");
            entrada.EsperarListo(TimeSpan.FromSeconds(espera));

            // Evidencia de lo que había en pantalla justo antes de actuar.
            string antes = Path.GetFullPath(Path.Combine(CarpetaCapturas, $"paso_{DateTime.Now:yyyyMMdd_HHmmss_fff}_antes.png"));
            var (anchoAntes, altoAntes) = fuente.Capturar(antes) ?? throw new UnreachableException("una ventana no se acaba");
            Console.WriteLine($"antes -> {antes}");
            // Otra vez: mientras se esperaba el foco, la pantalla pudo cambiar.
            ComprobarQueNoEsGasto(pack, identificador, fuente, anchoAntes, altoAntes);

            switch (opciones)
            {
                case ["clic", var sx, var sy] when int.TryParse(sx, out int x) && int.TryParse(sy, out int y):
                    entrada.Clic(x, y);
                    Console.WriteLine($"clic en ({x}, {y})");
                    break;
                case ["tecla", var nombre]:
                    entrada.Tecla(nombre);
                    Console.WriteLine($"tecla {nombre.ToUpperInvariant()}");
                    break;
                default:
                    return Uso();
            }
            Thread.Sleep(despues);
        }

        string png = Path.GetFullPath(Path.Combine(CarpetaCapturas, $"paso_{DateTime.Now:yyyyMMdd_HHmmss_fff}.png"));
        var (ancho, alto) = fuente.Capturar(png) ?? throw new UnreachableException("una ventana no se acaba");
        Console.WriteLine($"captura {ancho}x{alto} -> {png}");
        return 0;
    }

    /// <summary>Corta el paso si la pantalla es, o se parece a, una de gasto, o si no se puede saber.</summary>
    private static void ComprobarQueNoEsGasto(Pack.Pack pack, Identificador identificador, Fuente fuente, int ancho, int alto)
    {
        if (!pack.EsDelTamano(ancho, alto))
            throw new InvalidOperationException(
                $"la ventana mide {ancho}x{alto}: sin {pack.Config.Juego.Ancho}x{pack.Config.Juego.Alto} no puedo comprobar que no sea una pantalla de gasto. No envié nada");
        var id = identificador.Identificar(fuente);
        if (identificador.GastoCercano(id) is string gasto)
            throw new InvalidOperationException($"la pantalla parece {gasto}, donde se gasta moneda: no envié nada");
        Console.WriteLine($"pantalla: {id.Nombre}, no es de gasto");
    }

    private static int Opcion(List<string> opciones, string nombre, int porDefecto)
    {
        int i = opciones.IndexOf(nombre);
        if (i < 0 || i + 1 >= opciones.Count || !int.TryParse(opciones[i + 1], out int valor) || valor < 0)
            return porDefecto;
        opciones.RemoveRange(i, 2);
        return valor;
    }
}

using Vulpes.Pack;
using Vulpes.Vision;

namespace Vulpes;

/// <summary>Comandos para rehacer plantillas sin tocar código ni instalar Python.</summary>
internal static class Taller
{
    /// <summary>vulpes plantillas: vuelve a cortar todas las plantillas del pack.</summary>
    public static int Plantillas(Pack.Pack pack)
    {
        foreach (string nombre in Cortador.Cortar(pack, todas: true))
        {
            var p = pack.BuscarPlantilla(nombre)!;
            Console.WriteLine($"  {pack.PantallaDe(p).Nombre,-12} {nombre,-22} {p.Recorte[2]}x{p.Recorte[3]} desde {p.Captura}");
        }
        return 0;
    }

    /// <summary>
    /// vulpes fix NOMBRE [--recorte X Y ANCHO ALTO] [--captura ARCHIVO] [--pantalla PANTALLA]:
    /// ajusta pack.toml si hace falta, corta la plantilla y la prueba contra todas las capturas.
    /// </summary>
    public static int Fix(string carpeta, List<string> args)
    {
        int[]? recorte = Enteros(args, "--recorte", 4);
        string? captura = Texto(args, "--captura");
        string? pantalla = Texto(args, "--pantalla");
        if (args is not [var nombre])
            throw new ArgumentException("uso: vulpes fix NOMBRE [--recorte X Y ANCHO ALTO] [--captura ARCHIVO] [--pantalla PANTALLA]");

        var pack = Pack.Pack.Cargar(carpeta);
        if (recorte is not null || captura is not null)
            pack = Editar(pack, nombre, pantalla, captura, recorte);
        var p = pack.BuscarPlantilla(nombre)
            ?? throw new ArgumentException($"no hay plantilla \"{nombre}\"; para crearla da --pantalla, --captura y --recorte");

        Cortador.Cortar(pack, p);
        Console.WriteLine($"cortada {nombre}: {p.Recorte[2]}x{p.Recorte[3]} en ({p.Recorte[0]}, {p.Recorte[1]}) de {p.Captura}\n");
        return Probar(pack, p);
    }

    /// <summary>Escribe el cambio en pack.toml; si el resultado no valida, deja el archivo como estaba.</summary>
    private static Pack.Pack Editar(Pack.Pack pack, string nombre, string? pantalla, string? captura, int[]? recorte)
    {
        string original = File.ReadAllText(pack.Archivo);
        File.WriteAllText(pack.Archivo, EditorPack.FijarPlantilla(original, nombre, pantalla, captura, recorte));
        try
        {
            var nuevo = Pack.Pack.Cargar(pack.Carpeta);
            var p = nuevo.BuscarPlantilla(nombre);
            // El editor trabaja por líneas: se confirma leyendo el TOML de nuevo que el cambio quedó donde debía.
            if (p is null || (recorte is not null && !p.Recorte.SequenceEqual(recorte)) || (captura is not null && p.Captura != captura))
                throw new InvalidDataException($"{pack.Archivo}: el cambio de {nombre} no quedó como se pidió");
            Console.WriteLine($"pack.toml actualizado: {nombre}");
            return nuevo;
        }
        catch
        {
            File.WriteAllText(pack.Archivo, original);
            throw;
        }
    }

    /// <summary>Puntaje de la plantilla en cada captura: debe superar el umbral solo en las de su pantalla.</summary>
    private static int Probar(Pack.Pack pack, PlantillaConfig p)
    {
        var identificador = new Identificador(pack);
        var pantalla = pack.PantallaDe(p);
        var archivos = Directory.GetFiles(pack.Capturas, "*.png").Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();
        using var fuente = Fuente.Carpeta(pack.Capturas, pack.Plantillas);

        var propias = new List<(string Archivo, float Puntaje)>();
        var ajenas = new List<(string Archivo, float Puntaje)>();
        foreach (string? archivo in archivos)
        {
            var (ancho, alto) = fuente.Capturar() ?? throw new InvalidOperationException("la carpeta cambió durante fix");
            if (!pack.EsDelTamano(ancho, alto))
                continue;
            float puntaje = identificador.PuntajeDe(fuente, p);
            bool propia = identificador.Esperada(archivo!) == pantalla.Nombre;
            (propia ? propias : ajenas).Add((archivo!, puntaje));
            string marca = (puntaje >= pantalla.Umbral) == propia ? "OK " : "MAL";
            string origen = archivo == p.Captura ? "  (su captura de origen: 1.000 no prueba nada)" : "";
            Console.WriteLine($"  {marca} {archivo,-26} {puntaje:0.000}  {(propia ? pantalla.Nombre : "otra")}{origen}");
        }

        float minPropia = propias.Where(c => c.Archivo != p.Captura).Select(c => c.Puntaje).DefaultIfEmpty(float.NaN).Min();
        float maxAjena = ajenas.Select(c => c.Puntaje).DefaultIfEmpty(0).Max();
        Console.WriteLine();
        string peor = float.IsNaN(minPropia) ? "ninguna" : minPropia.ToString("0.000");
        Console.WriteLine($"umbral de {pantalla.Nombre}: {pantalla.Umbral:0.00}   peor propia: {peor}   mejor ajena: {maxAjena:0.000}");

        bool bien = propias.All(c => c.Puntaje >= pantalla.Umbral) && ajenas.All(c => c.Puntaje < pantalla.Umbral);
        if (float.IsNaN(minPropia))
            Console.WriteLine($"aviso: solo se probó con su captura de origen. Agrega otra como {pantalla.Nombre}_2.png en {pack.Capturas}");
        else if (minPropia > maxAjena)
            Console.WriteLine($"separa bien; un umbral entre {maxAjena:0.000} y {minPropia:0.000} funciona (punto medio {(minPropia + maxAjena) / 2:0.00})");
        else
            Console.WriteLine("no separa: hay una captura ajena con más puntaje que una propia. Prueba otro recorte");
        Console.WriteLine(bien ? "pasa" : "falla");
        return bien ? 0 : 1;
    }

    private static int[]? Enteros(List<string> args, string nombre, int cuantos)
    {
        int i = args.IndexOf(nombre);
        if (i < 0)
            return null;
        if (i + cuantos >= args.Count)
            throw new ArgumentException($"{nombre} necesita {cuantos} números");
        var valores = new int[cuantos];
        for (int k = 0; k < cuantos; k++)
            if (!int.TryParse(args[i + 1 + k], out valores[k]))
                throw new ArgumentException($"{nombre}: \"{args[i + 1 + k]}\" no es un número entero");
        args.RemoveRange(i, cuantos + 1);
        return valores;
    }

    private static string? Texto(List<string> args, string nombre)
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

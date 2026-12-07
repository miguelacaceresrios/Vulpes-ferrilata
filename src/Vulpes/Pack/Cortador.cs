using Vulpes.Vision;

namespace Vulpes.Pack;

/// <summary>Corta las plantillas desde las capturas que declara el pack. Reemplaza a tools/plantillas.py.</summary>
public static class Cortador
{
    /// <summary>
    /// Corta las plantillas que faltan o que son más viejas que pack.toml o que su captura; con
    /// <paramref name="todas"/>, todas. Devuelve los nombres cortados.
    /// </summary>
    public static List<string> Cortar(Pack pack, bool todas = false)
    {
        Directory.CreateDirectory(pack.Plantillas);
        var cortadas = new List<string>();
        foreach (var p in pack.TodasLasPlantillas)
        {
            if (!todas && AlDia(pack, p))
                continue;
            Cortar(pack, p);
            cortadas.Add(p.Nombre);
        }
        return cortadas;
    }

    public static void Cortar(Pack pack, PlantillaConfig p)
    {
        string captura = pack.RutaCaptura(p);
        if (!File.Exists(captura))
            throw new InvalidDataException($"{p.Nombre}: no existe la captura {captura}");
        Directory.CreateDirectory(pack.Plantillas);
        using var fuente = Fuente.Carpeta(captura);
        var (ancho, alto) = fuente.Capturar() ?? throw new InvalidDataException($"{captura}: sin cuadros");
        if (!pack.EsDelTamano(ancho, alto))
            throw new InvalidDataException(
                $"{p.Captura} mide {ancho}x{alto}, el pack espera {pack.Config.Juego.Ancho}x{pack.Config.Juego.Alto}");
        fuente.GuardarRegion(Pack.RecorteDe(p), pack.RutaPlantilla(p));
    }

    // Por fecha y no por contenido: basta con que pack.toml o la captura cambien para volver a cortar.
    private static bool AlDia(Pack pack, PlantillaConfig p)
    {
        var plantilla = new FileInfo(pack.RutaPlantilla(p));
        if (!plantilla.Exists)
            return false;
        var origen = new[] { pack.Archivo, pack.RutaCaptura(p) }.Where(File.Exists).Select(File.GetLastWriteTimeUtc);
        return origen.All(t => plantilla.LastWriteTimeUtc >= t);
    }
}

using Vulpes.Vision;

namespace Vulpes.Pack;

public readonly record struct Puntaje(string Pantalla, float Valor, float Umbral)
{
    public bool Supera => Valor >= Umbral;
}

/// <summary>Qué pantalla es el cuadro actual. Ganadora null = desconocido.</summary>
public sealed record Identificacion(string? Ganadora, IReadOnlyList<Puntaje> Puntajes)
{
    public const string Desconocido = "desconocido";
    public string Nombre => Ganadora ?? Desconocido;
}

/// <summary>
/// Decide la pantalla comparando cada plantilla solo en su zona y a su tamaño original: las capturas ya están
/// normalizadas, así que no hace falta probar escalas.
/// </summary>
public sealed class Identificador(Pack pack)
{
    public Identificacion Identificar(Fuente fuente)
    {
        var puntajes = new List<Puntaje>();
        foreach (var s in pack.Config.Pantalla)
        {
            float mejor = s.Plantilla.Max(p => PuntajeDe(fuente, p));
            puntajes.Add(new Puntaje(s.Nombre, mejor, s.Umbral));
        }
        puntajes.Sort((a, b) => b.Valor.CompareTo(a.Valor));
        var ganadora = puntajes.FirstOrDefault(p => p.Supera);
        return new Identificacion(ganadora.Pantalla, puntajes);
    }

    /// <summary>Puntaje de una plantilla en su zona del cuadro actual; 0 si no cabe.</summary>
    public float PuntajeDe(Fuente fuente, PlantillaConfig p)
    {
        int ancho = p.Recorte[2];
        var encontradas = fuente.Comparar(pack.RegionDe(p), normalizar: false, ancho, ancho, 1, p.Nombre);
        return encontradas.Count > 0 ? encontradas[0].Puntaje : 0;
    }

    /// <summary>Pantalla que debería ser una captura según su nombre: "menu.png" o "menu_2.png" → menu.</summary>
    public string? Esperada(string archivo)
    {
        string nombre = Path.GetFileNameWithoutExtension(archivo);
        return pack.Config.Pantalla
            .Select(s => s.Nombre)
            .Where(n => nombre == n || nombre.StartsWith(n + "_", StringComparison.Ordinal))
            .MaxBy(n => n.Length);
    }
}

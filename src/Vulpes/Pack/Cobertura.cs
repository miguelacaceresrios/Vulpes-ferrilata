namespace Vulpes.Pack;

public enum Nivel { SinCaptura, OtroTamano, SinPantalla, SoloOrigen, Cubierta }

/// <param name="Pruebas">Capturas de la pantalla que no sirvieron para cortar ninguna de sus plantillas.</param>
public readonly record struct FilaCobertura(string Estado, Nivel Nivel, int Plantillas, int Capturas, int Pruebas);

/// <summary>Qué estados de la run tienen pantalla en el pack y capturas que la prueben de verdad.</summary>
public static class Cobertura
{
    /// <summary>
    /// Nombre que da una captura: "trivia.png" o "trivia_2.png" → trivia. Gana el nombre más largo para que
    /// "recompensa_jefe_2.png" no cuente como recompensa.
    /// </summary>
    public static string? EtiquetaDe(string archivo, IEnumerable<string> nombres)
    {
        string base_ = Path.GetFileNameWithoutExtension(archivo);
        return nombres
            .Where(n => base_ == n || base_.StartsWith(n + "_", StringComparison.Ordinal))
            .MaxBy(n => n.Length);
    }

    /// <param name="capturas">Nombres de archivo de las capturas del tamaño del pack.</param>
    /// <param name="otroTamano">Capturas que existen pero no miden lo que el pack espera.</param>
    public static List<FilaCobertura> Calcular(Pack pack, IReadOnlyCollection<string> capturas, IReadOnlyCollection<string>? otroTamano = null)
    {
        var malas = (otroTamano ?? []).Select(a => EtiquetaDe(a, pack.Config.Estados.Concat(pack.Config.Pantalla.Select(s => s.Nombre)))).ToHashSet();
        var pantallas = pack.Config.Pantalla.ToDictionary(s => s.Nombre);
        var nombres = pack.Config.Estados.Concat(pantallas.Keys).Distinct().ToList();
        var etiquetas = capturas.Select(a => (Archivo: a, Etiqueta: EtiquetaDe(a, nombres))).ToList();

        var filas = new List<FilaCobertura>();
        foreach (string estado in nombres)
        {
            var propias = etiquetas.Where(e => e.Etiqueta == estado).Select(e => e.Archivo).ToList();
            if (!pantallas.TryGetValue(estado, out var pantalla))
            {
                var nivel0 = propias.Count > 0 ? Nivel.SinPantalla : malas.Contains(estado) ? Nivel.OtroTamano : Nivel.SinCaptura;
                filas.Add(new(estado, nivel0, 0, propias.Count, 0));
                continue;
            }
            var origenes = pantalla.Plantilla.Select(p => p.Captura).ToHashSet();
            int pruebas = propias.Count(a => !origenes.Contains(a));
            var nivel = pruebas > 0 ? Nivel.Cubierta : Nivel.SoloOrigen;
            filas.Add(new(estado, nivel, pantalla.Plantilla.Count, propias.Count, pruebas));
        }
        return filas;
    }
}

namespace Vulpes.Pack;

/// <summary>
/// Cambia pack.toml línea por línea para conservar comentarios y orden; Tomlyn reescribiría el archivo entero.
/// Solo entiende el formato del pack: una clave `clave = valor` por línea dentro de cada bloque.
/// </summary>
public static class EditorPack
{
    private const string Pantalla = "[[pantalla]]";
    private const string Plantilla = "[[pantalla.plantilla]]";

    /// <summary>
    /// Cambia la captura o el recorte de una plantilla. Si no existe, la crea dentro de
    /// <paramref name="pantalla"/>, y crea la pantalla con umbral 0.80 si tampoco existe.
    /// </summary>
    public static string FijarPlantilla(string texto, string nombre, string? pantalla, string? captura, int[]? recorte)
    {
        string nl = texto.Contains("\r\n") ? "\r\n" : "\n";
        var lineas = texto.Split(nl).ToList();

        int bloque = BuscarBloque(lineas, Plantilla, nombre);
        if (bloque >= 0)
        {
            if (captura is not null) Fijar(lineas, bloque, "captura", Cadena(captura));
            if (recorte is not null) Fijar(lineas, bloque, "recorte", Lista(recorte));
            return string.Join(nl, lineas);
        }

        if (pantalla is null || captura is null || recorte is null)
            throw new ArgumentException($"no hay plantilla \"{nombre}\"; para crearla da --pantalla, --captura y --recorte");
        string[] nueva = ["", Plantilla, $"nombre = {Cadena(nombre)}", $"captura = {Cadena(captura)}", $"recorte = {Lista(recorte)}"];

        int sp = BuscarBloque(lineas, Pantalla, pantalla);
        if (sp < 0)
        {
            while (lineas.Count > 0 && lineas[^1].Trim() == "")
                lineas.RemoveAt(lineas.Count - 1);
            lineas.AddRange(["", Pantalla, $"nombre = {Cadena(pantalla)}", "umbral = 0.80", .. nueva, ""]);
        }
        else
        {
            int fin = sp + 1;
            while (fin < lineas.Count && lineas[fin].Trim() != Pantalla)
                fin++;
            // Los comentarios justo encima del siguiente [[pantalla]] son suyos: la plantilla va antes.
            while (fin > sp + 1 && (lineas[fin - 1].Trim() == "" || lineas[fin - 1].TrimStart().StartsWith('#')))
                fin--;
            lineas.InsertRange(fin, nueva);
        }
        return string.Join(nl, lineas);
    }

    /// <summary>Línea de cabecera del bloque <paramref name="cabecera"/> cuyo nombre es <paramref name="nombre"/>, o -1.</summary>
    private static int BuscarBloque(List<string> lineas, string cabecera, string nombre)
    {
        for (int i = 0; i < lineas.Count; i++)
        {
            if (lineas[i].Trim() != cabecera)
                continue;
            for (int j = i + 1; j < lineas.Count && !EsCabecera(lineas[j]); j++)
                if (Clave(lineas[j]) is ("nombre", var v) && v == Cadena(nombre))
                    return i;
        }
        return -1;
    }

    private static void Fijar(List<string> lineas, int bloque, string clave, string valor)
    {
        int ultima = bloque;
        for (int j = bloque + 1; j < lineas.Count && !EsCabecera(lineas[j]); j++)
        {
            var kv = Clave(lineas[j]);
            if (kv is null)
                continue;
            if (kv.Value.Clave == clave)
            {
                string sangria = lineas[j][..(lineas[j].Length - lineas[j].TrimStart().Length)];
                lineas[j] = $"{sangria}{clave} = {valor}";
                return;
            }
            ultima = j;
        }
        lineas.Insert(ultima + 1, $"{clave} = {valor}");
    }

    private static bool EsCabecera(string linea) => linea.TrimStart().StartsWith('[');

    /// <summary>Clave y valor sin comentario final; null en líneas vacías, comentarios o cabeceras.</summary>
    private static (string Clave, string Valor)? Clave(string linea)
    {
        string t = linea.Trim();
        int igual = t.IndexOf('=');
        if (t.Length == 0 || t[0] is '#' or '[' || igual < 0)
            return null;
        string valor = t[(igual + 1)..].Trim();
        int fin = valor.StartsWith('"') ? valor.IndexOf('"', 1) + 1 : valor.IndexOf('#');
        if (fin > 0)
            valor = valor[..fin].TrimEnd();
        return (t[..igual].Trim(), valor);
    }

    private static string Cadena(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static string Lista(int[] v) => "[" + string.Join(", ", v) + "]";
}

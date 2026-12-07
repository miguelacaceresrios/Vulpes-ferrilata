using Tomlyn;
using Tomlyn.Serialization;
using Vulpes.Vision;

namespace Vulpes.Pack;

public sealed class JuegoConfig
{
    [TomlPropertyName("titulo_ventana")] public string TituloVentana { get; set; } = "";
    public int Ancho { get; set; }
    public int Alto { get; set; }
}

public sealed class BusquedaConfig
{
    public int Margen { get; set; } = 24;
}

public sealed class PlantillaConfig
{
    public string Nombre { get; set; } = "";
    public string Captura { get; set; } = "";
    /// <summary>x, y, ancho, alto en la captura de origen.</summary>
    public int[] Recorte { get; set; } = [];
    /// <summary>Holgura propia; si falta, la de [busqueda].</summary>
    public int? Margen { get; set; }
}

public sealed class PantallaConfig
{
    public string Nombre { get; set; } = "";
    public float Umbral { get; set; }
    /// <summary>Pantalla donde se gasta moneda: Vulpes nunca envía entradas en ella.</summary>
    public bool Gasto { get; set; }
    public List<PlantillaConfig> Plantilla { get; set; } = [];
}

public sealed class PackToml
{
    /// <summary>Pantallas que una run debe reconocer; solo sirve para medir cobertura.</summary>
    public List<string> Estados { get; set; } = [];
    public JuegoConfig Juego { get; set; } = new();
    public BusquedaConfig Busqueda { get; set; } = new();
    public List<PantallaConfig> Pantalla { get; set; } = [];
}

[TomlSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[TomlSerializable(typeof(PackToml))]
internal partial class PackContexto : TomlSerializerContext;

/// <summary>Un pack cargado y validado: lo que cambia con cada parche del juego.</summary>
public sealed class Pack
{
    public required string Carpeta { get; init; }
    public required PackToml Config { get; init; }

    public string Archivo => Path.Combine(Carpeta, "pack.toml");
    public string Capturas => Path.Combine(Carpeta, "capturas");
    public string Plantillas => Path.Combine(Carpeta, "templates");

    public string RutaPlantilla(PlantillaConfig p) => Path.Combine(Plantillas, p.Nombre + ".png");
    public string RutaCaptura(PlantillaConfig p) => Path.Combine(Capturas, p.Captura);
    public static Region RecorteDe(PlantillaConfig p) => new(p.Recorte[0], p.Recorte[1], p.Recorte[2], p.Recorte[3]);

    public IEnumerable<PlantillaConfig> TodasLasPlantillas => Config.Pantalla.SelectMany(s => s.Plantilla);

    public PlantillaConfig? BuscarPlantilla(string nombre) => TodasLasPlantillas.FirstOrDefault(p => p.Nombre == nombre);

    public PantallaConfig PantallaDe(PlantillaConfig p) => Config.Pantalla.First(s => s.Plantilla.Contains(p));

    public bool EsDelTamano(int ancho, int alto) => ancho == Config.Juego.Ancho && alto == Config.Juego.Alto;

    public static Pack Cargar(string carpeta)
    {
        string ruta = Path.Combine(carpeta, "pack.toml");
        var config = TomlSerializer.Deserialize(File.ReadAllText(ruta), PackContexto.Default.PackToml)
            ?? throw new InvalidDataException($"{ruta}: vacío");
        var pack = new Pack { Carpeta = carpeta, Config = config };
        pack.Validar(ruta);
        return pack;
    }

    /// <summary>Zona donde se busca una plantilla: su recorte original con holgura, recortada al cuadro.</summary>
    public Region RegionDe(PlantillaConfig p)
    {
        int m = p.Margen ?? Config.Busqueda.Margen;
        int x0 = Math.Max(0, p.Recorte[0] - m), y0 = Math.Max(0, p.Recorte[1] - m);
        int x1 = Math.Min(Config.Juego.Ancho, p.Recorte[0] + p.Recorte[2] + m);
        int y1 = Math.Min(Config.Juego.Alto, p.Recorte[1] + p.Recorte[3] + m);
        return new Region(x0, y0, x1 - x0, y1 - y0);
    }

    private void Validar(string ruta)
    {
        var errores = new List<string>();
        var j = Config.Juego;
        if (string.IsNullOrWhiteSpace(j.TituloVentana)) errores.Add("[juego] falta titulo_ventana");
        if (j.Ancho <= 0 || j.Alto <= 0) errores.Add("[juego] ancho y alto deben ser positivos");
        if (Config.Busqueda.Margen < 0) errores.Add("[busqueda] margen negativo");

        var nombres = new HashSet<string>();
        foreach (var s in Config.Pantalla)
        {
            if (!nombres.Add("pantalla:" + s.Nombre)) errores.Add($"pantalla repetida: {s.Nombre}");
            if (s.Umbral is <= 0 or > 1) errores.Add($"{s.Nombre}: umbral debe estar en (0, 1]");
            if (s.Plantilla.Count == 0) errores.Add($"{s.Nombre}: no tiene plantillas");
            foreach (var p in s.Plantilla)
            {
                if (!nombres.Add("plantilla:" + p.Nombre)) errores.Add($"plantilla repetida: {p.Nombre}");
                if (p.Recorte is not [var x, var y, var w, var h] || x < 0 || y < 0 || w <= 0 || h <= 0
                    || x + w > j.Ancho || y + h > j.Alto)
                    errores.Add($"{p.Nombre}: recorte debe ser [x, y, ancho, alto] dentro de {j.Ancho}x{j.Alto}");
                if (p.Margen < 0) errores.Add($"{p.Nombre}: margen negativo");
            }
        }
        if (errores.Count > 0)
            throw new InvalidDataException($"{ruta}:\n  " + string.Join("\n  ", errores));
    }
}

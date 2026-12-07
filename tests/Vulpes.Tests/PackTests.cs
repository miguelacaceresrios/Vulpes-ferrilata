using Vulpes.Pack;
using Vulpes.Vision;

namespace Vulpes.Tests;

public class PackTests
{
    private static string RaizRepo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CLAUDE.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("no encuentro la raíz del repo");
    }

    private static Pack.Pack PackTemporal(string toml)
    {
        string dir = Path.Combine(Path.GetTempPath(), "vulpes-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "pack.toml"), toml);
        return Pack.Pack.Cargar(dir);
    }

    private const string Minimo = """
        estados = ["menu", "trivia", "tienda", "recompensa", "recompensa_jefe"]
        [juego]
        titulo_ventana = "X"
        ancho = 1920
        alto = 1080
        [[pantalla]]
        nombre = "menu"
        umbral = 0.8
        [[pantalla.plantilla]]
        nombre = "menu_botones"
        captura = "menu.png"
        recorte = [0, 0, 10, 10]
        [[pantalla]]
        nombre = "tienda"
        umbral = 0.8
        gasto = true
        [[pantalla.plantilla]]
        nombre = "tienda_leave"
        captura = "tienda.png"
        recorte = [0, 0, 10, 10]
        """;

    [Theory]
    [InlineData("recompensa_jefe_2.png", "recompensa_jefe")]
    [InlineData("recompensa.png", "recompensa")]
    [InlineData("recompensa_3.png", "recompensa")]
    [InlineData("menus.png", null)]
    [InlineData("transicion.png", null)]
    public void La_etiqueta_sale_del_nombre_mas_largo(string archivo, string? esperada)
    {
        string[] nombres = ["menu", "recompensa", "recompensa_jefe", "trivia"];
        Assert.Equal(esperada, Cobertura.EtiquetaDe(archivo, nombres));
    }

    [Fact]
    public void El_toml_lee_estados_y_gasto()
    {
        var pack = PackTemporal(Minimo);
        Assert.Equal(5, pack.Config.Estados.Count);
        Assert.True(pack.Config.Pantalla.Single(s => s.Nombre == "tienda").Gasto);
        Assert.False(pack.Config.Pantalla.Single(s => s.Nombre == "menu").Gasto);
    }

    [Fact]
    public void Cobertura_distingue_origen_prueba_y_otro_tamano()
    {
        var pack = PackTemporal(Minimo);
        var filas = Cobertura.Calcular(pack, ["menu.png", "menu_2.png", "tienda.png", "trivia_2.png"], ["recompensa.png"])
            .ToDictionary(f => f.Estado);
        Assert.Equal(Nivel.Cubierta, filas["menu"].Nivel);
        Assert.Equal(1, filas["menu"].Pruebas);
        Assert.Equal(Nivel.SoloOrigen, filas["tienda"].Nivel);
        Assert.Equal(Nivel.SinPantalla, filas["trivia"].Nivel);
        Assert.Equal(Nivel.OtroTamano, filas["recompensa"].Nivel);
        Assert.Equal(Nivel.SinCaptura, filas["recompensa_jefe"].Nivel);
    }

    [Fact]
    public void Validar_rechaza_recorte_fuera_y_umbral_invalido()
    {
        string texto = Minimo.ReplaceLineEndings("\n");
        int primero = texto.IndexOf("recorte = [0, 0, 10, 10]", StringComparison.Ordinal);
        string malo = (texto[..primero] + "recorte = [1915, 0, 10, 10]" + texto[(primero + "recorte = [0, 0, 10, 10]".Length)..])
            .Replace("umbral = 0.8\ngasto", "umbral = 1.5\ngasto");
        var e = Assert.Throws<InvalidDataException>(() => PackTemporal(malo));
        Assert.Contains("tienda: umbral", e.Message);
        Assert.Contains("menu_botones: recorte", e.Message);
    }

    /// <summary>Con las capturas reales del pack (no están en git): la pantalla de Extract bloquea entradas.</summary>
    [Fact]
    public void La_pantalla_de_extract_se_reconoce_como_gasto()
    {
        string raiz = RaizRepo();
        string capturas = Path.Combine(raiz, "packs", "limbus", "capturas");
        if (!File.Exists(Path.Combine(capturas, "extraccion.png")) || !File.Exists(Path.Combine(capturas, "menu_2.png")))
            Assert.Skip("faltan capturas del pack: no están en git");

        var pack = Pack.Pack.Cargar(Path.Combine(raiz, "packs", "limbus"));
        Cortador.Cortar(pack);
        var identificador = new Identificador(pack);

        using (var f = Fuente.Carpeta(Path.Combine(capturas, "extraccion.png"), pack.Plantillas))
        {
            f.Capturar();
            var id = identificador.Identificar(f);
            Assert.Equal("extraccion", id.Ganadora);
            Assert.Equal("extraccion", identificador.GastoCercano(id));
        }
        using (var f = Fuente.Carpeta(Path.Combine(capturas, "menu_2.png"), pack.Plantillas))
        {
            f.Capturar();
            var id = identificador.Identificar(f);
            Assert.Equal("menu", id.Ganadora);
            Assert.Null(identificador.GastoCercano(id));
        }
    }
}

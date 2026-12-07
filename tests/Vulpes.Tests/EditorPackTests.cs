using Vulpes.Pack;

namespace Vulpes.Tests;

public class EditorPackTests
{
    private const string Base = """
        # cabecera
        [juego]
        titulo_ventana = "X"
        ancho = 1920
        alto = 1080

        # Lobby
        [[pantalla]]
        nombre = "menu"
        umbral = 0.80

        [[pantalla.plantilla]]
        nombre = "menu_botones"
        captura = "menu.png"
        recorte = [1, 2, 3, 4]   # comentario al final

        # Drive
        [[pantalla]]
        nombre = "drive"
        umbral = 0.80

        [[pantalla.plantilla]]
        nombre = "drive_radar"
        captura = "drive.png"
        recorte = [5, 6, 7, 8]
        """;

    [Fact]
    public void Cambiar_recorte_toca_solo_esa_linea()
    {
        string nuevo = EditorPack.FijarPlantilla(Base, "menu_botones", null, null, [10, 20, 30, 40]);
        var antes = Base.Split('\n');
        var despues = nuevo.Split('\n');
        Assert.Equal(antes.Length, despues.Length);
        var distintas = antes.Zip(despues).Where(p => p.First != p.Second).ToList();
        Assert.Single(distintas);
        Assert.Equal("recorte = [10, 20, 30, 40]", distintas[0].Second);
    }

    [Fact]
    public void Plantilla_nueva_va_antes_del_comentario_de_la_pantalla_siguiente()
    {
        string nuevo = EditorPack.FijarPlantilla(Base, "menu_logo", "menu", "menu_2.png", [1, 1, 9, 9]);
        int logo = nuevo.IndexOf("nombre = \"menu_logo\"", StringComparison.Ordinal);
        int drive = nuevo.IndexOf("# Drive", StringComparison.Ordinal);
        Assert.True(logo > 0 && logo < drive, nuevo);
        Assert.Contains("captura = \"menu_2.png\"", nuevo);
    }

    [Fact]
    public void Pantalla_nueva_se_agrega_al_final_con_umbral_por_defecto()
    {
        string nuevo = EditorPack.FijarPlantilla(Base, "trivia_signo", "trivia", "trivia.png", [1, 1, 9, 9]);
        int pantalla = nuevo.IndexOf("nombre = \"trivia\"", StringComparison.Ordinal);
        Assert.True(pantalla > nuevo.IndexOf("drive_radar", StringComparison.Ordinal));
        Assert.Contains("umbral = 0.80", nuevo[pantalla..]);
    }

    [Fact]
    public void Plantilla_inexistente_sin_datos_es_error()
    {
        Assert.Throws<ArgumentException>(() => EditorPack.FijarPlantilla(Base, "menu_botnes", null, null, [1, 1, 1, 1]));
    }

    [Fact]
    public void Respeta_saltos_de_linea_de_windows()
    {
        string crlf = Base.Replace("\n", "\r\n");
        string nuevo = EditorPack.FijarPlantilla(crlf, "drive_radar", null, "drive_2.png", null);
        Assert.DoesNotContain("\r\r", nuevo);
        Assert.Equal(crlf.Split("\r\n").Length, nuevo.Split("\r\n").Length);
        Assert.Contains("captura = \"drive_2.png\"\r\n", nuevo);
    }
}

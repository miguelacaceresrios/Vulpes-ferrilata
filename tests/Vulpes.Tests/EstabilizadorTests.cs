using Vulpes.Pack;

namespace Vulpes.Tests;

public class EstabilizadorTests
{
    private static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    [Fact]
    public void Un_solo_cuadro_no_basta()
    {
        var e = new Estabilizador(Ms(300));
        Assert.Null(e.Observar("menu", Ms(0)));
        Assert.Null(e.Estable);
    }

    [Fact]
    public void Se_confirma_al_cumplir_el_tiempo_y_solo_una_vez()
    {
        var e = new Estabilizador(Ms(300));
        Assert.Null(e.Observar("menu", Ms(0)));
        Assert.Null(e.Observar("menu", Ms(200)));
        Assert.Equal("menu", e.Observar("menu", Ms(300)));
        Assert.Null(e.Observar("menu", Ms(600)));
        Assert.Equal("menu", e.Estable);
    }

    [Fact]
    public void Un_cuadro_suelto_de_otra_pantalla_reinicia_la_cuenta()
    {
        var e = new Estabilizador(Ms(300));
        e.Observar("mapa", Ms(0));
        e.Observar("desconocido", Ms(250)); // transición
        Assert.Null(e.Observar("mapa", Ms(320)));
        Assert.Null(e.Observar("mapa", Ms(500)));
        Assert.Equal("mapa", e.Observar("mapa", Ms(620)));
    }

    [Fact]
    public void Tras_reiniciar_la_misma_pantalla_vuelve_a_anunciarse()
    {
        var e = new Estabilizador(Ms(100));
        e.Observar("tienda", Ms(0));
        Assert.Equal("tienda", e.Observar("tienda", Ms(100)));
        e.Reiniciar();
        e.Observar("tienda", Ms(200));
        Assert.Equal("tienda", e.Observar("tienda", Ms(300)));
    }
}

using System.Diagnostics;
using Vulpes.Vision;

namespace Vulpes;

internal static class Program
{
    // Título de la ventana de Limbus en Windows. Pasará a pack.toml en el bloque 2.
    private const string TituloJuego = "LimbusCompany";

    private static int Main(string[] args)
    {
        try
        {
            return args switch
            {
                ["run", "--dry", .. var resto] => RunDry(resto),
                _ => Uso(),
            };
        }
        catch (VisionException e)
        {
            Console.Error.WriteLine($"error de visión ({e.Codigo}): {e.Message}");
            return 2;
        }
    }

    private static int Uso()
    {
        Console.Error.WriteLine("uso: vulpes run --dry [--cuadros N]");
        return 1;
    }

    /// <summary>Solo mira: captura cuadros en vivo sin enviar ninguna entrada al juego.</summary>
    private static int RunDry(string[] resto)
    {
        int cuadros = resto is ["--cuadros", var n] && int.TryParse(n, out int v) && v > 0 ? v : 10;
        var carpeta = Path.Combine("local", "logs", "screenshots");
        Directory.CreateDirectory(carpeta);

        var reloj = Stopwatch.StartNew();
        using var fuente = Fuente.Ventana(TituloJuego);
        Console.WriteLine($"ventana \"{TituloJuego}\" abierta en {reloj.ElapsedMilliseconds} ms");

        for (int i = 0; i < cuadros; i++)
        {
            reloj.Restart();
            string? png = i == 0 ? Path.Combine(carpeta, $"dry_{DateTime.Now:yyyyMMdd_HHmmss}.png") : null;
            var (ancho, alto) = fuente.Capturar(png) ?? throw new UnreachableException("una ventana no se acaba");
            Console.WriteLine($"cuadro {i}: {ancho}x{alto} en {reloj.ElapsedMilliseconds} ms{(png is null ? "" : $" -> {png}")}");
            if (i == 0 && ancho * 9 != alto * 16)
                Console.WriteLine($"aviso: {ancho}x{alto} no es 16:9; las plantillas suponen 16:9");
        }
        return 0;
    }
}

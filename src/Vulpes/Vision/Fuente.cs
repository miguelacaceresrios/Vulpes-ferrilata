using System.Text;

namespace Vulpes.Vision;

public sealed class VisionException(int codigo, string mensaje) : Exception(mensaje)
{
    public int Codigo { get; } = codigo;
}

public readonly record struct Region(int X, int Y, int Ancho, int Alto);

/// <summary>Mejor coincidencia de una plantilla; X e Y son su centro en el cuadro.</summary>
public readonly record struct Coincidencia(string Nombre, float Puntaje, int X, int Y, float Escala);

/// <summary>Una carpeta de capturas o la ventana del juego. Los píxeles se quedan en Rust.</summary>
public sealed unsafe class Fuente : IDisposable
{
    private const int ErrorMax = 512;
    private readonly FuenteHandle _handle;

    private Fuente(FuenteHandle handle) => _handle = handle;

    /// <summary>Abre una carpeta de PNG o un PNG suelto.</summary>
    public static Fuente Carpeta(string carpeta, string? plantillas = null) => Abrir(carpeta, plantillas);

    /// <summary>Captura en vivo la ventana con ese título exacto.</summary>
    public static Fuente Ventana(string titulo, string? plantillas = null) => Abrir("ventana:" + titulo, plantillas);

    private static Fuente Abrir(string origen, string? plantillas)
    {
        byte* err = stackalloc byte[ErrorMax];
        err[0] = 0;
        int codigo = Nativo.vf_open(origen, plantillas, out var handle, err, ErrorMax);
        if (codigo != Nativo.Ok)
        {
            handle.Dispose();
            throw new VisionException(codigo, Texto(err, ErrorMax));
        }
        return new Fuente(handle);
    }

    /// <summary>Toma el siguiente cuadro y devuelve su tamaño; null cuando una carpeta se acabó.</summary>
    public (int Ancho, int Alto)? Capturar(string? guardarPng = null)
    {
        byte* err = stackalloc byte[ErrorMax];
        err[0] = 0;
        int codigo = Nativo.vf_capture(_handle, guardarPng, out int ancho, out int alto, err, ErrorMax);
        return codigo switch
        {
            Nativo.Ok => (ancho, alto),
            Nativo.Fin => null,
            _ => throw new VisionException(codigo, Texto(err, ErrorMax)),
        };
    }

    /// <summary>Todas las plantillas en la región, de mayor a menor puntaje.</summary>
    public List<Coincidencia> Comparar(Region r, bool normalizar, int anchoMin, int anchoMax, int paso, string? plantilla = null,
        int maximo = 64)
    {
        byte* err = stackalloc byte[ErrorMax];
        err[0] = 0;
        var buffer = new VfResultado[maximo];
        nuint cuantos;
        int codigo;
        fixed (VfResultado* p = buffer)
        {
            codigo = Nativo.vf_match(_handle, r.X, r.Y, r.Ancho, r.Alto, normalizar ? 1 : 0, anchoMin, anchoMax, paso,
                plantilla, p, (nuint)maximo, out cuantos, err, ErrorMax);
        }
        if (codigo != Nativo.Ok)
            throw new VisionException(codigo, Texto(err, ErrorMax));

        int n = (int)Math.Min(cuantos, (nuint)maximo);
        var lista = new List<Coincidencia>(n);
        for (int i = 0; i < n; i++)
        {
            ref var v = ref buffer[i];
            fixed (byte* nombre = v.Nombre)
                lista.Add(new Coincidencia(Texto(nombre, Nativo.NombreMax), v.Puntaje, v.X, v.Y, v.Escala));
        }
        return lista;
    }

    /// <summary>Guarda en color una región del cuadro actual como PNG.</summary>
    public void GuardarRegion(Region r, string ruta)
    {
        byte* err = stackalloc byte[ErrorMax];
        err[0] = 0;
        int codigo = Nativo.vf_save_region(_handle, r.X, r.Y, r.Ancho, r.Alto, ruta, err, ErrorMax);
        if (codigo != Nativo.Ok)
            throw new VisionException(codigo, Texto(err, ErrorMax));
    }

    public void Dispose() => _handle.Dispose();

    private static string Texto(byte* p, int max)
    {
        int n = new ReadOnlySpan<byte>(p, max).IndexOf((byte)0);
        return Encoding.UTF8.GetString(p, n < 0 ? max : n);
    }
}

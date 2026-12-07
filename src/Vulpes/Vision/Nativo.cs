using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Vulpes.Vision;

/// <summary>Las funciones de vulpes_vision.dll. Contrato en src/vulpes-vision/src/ffi.rs.</summary>
internal static unsafe partial class Nativo
{
    private const string Dll = "vulpes_vision";

    public const int Ok = 0;
    public const int Fin = 1;
    public const int NombreMax = 64;

    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int vf_open(string capturas, string? plantillas, out FuenteHandle salida, byte* err, nuint errLen);

    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int vf_capture(FuenteHandle fuente, string? guardar, out int ancho, out int alto, byte* err, nuint errLen);

    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int vf_match(
        FuenteHandle fuente, int x, int y, int ancho, int alto, int normalizar, int anchoMin, int anchoMax, int paso,
        string? plantilla, VfResultado* resultados, nuint capacidad, out nuint cuantos, byte* err, nuint errLen);

    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int vf_save_region(FuenteHandle fuente, int x, int y, int ancho, int alto, string ruta, byte* err, nuint errLen);

    [LibraryImport(Dll)]
    public static partial int vf_close(nint fuente);
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct VfResultado
{
    public fixed byte Nombre[Nativo.NombreMax];
    public float Puntaje;
    public int X;
    public int Y;
    public float Escala;
}

/// <summary>Dueño de la fuente de Rust: la libera una sola vez, aunque se olvide el Dispose.</summary>
internal sealed class FuenteHandle() : SafeHandleZeroOrMinusOneIsInvalid(ownsHandle: true)
{
    protected override bool ReleaseHandle() => Nativo.vf_close(handle) == Nativo.Ok;
}

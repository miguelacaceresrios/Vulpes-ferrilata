namespace Vulpes.Control;

public sealed class EntradaCancelada(string motivo) : Exception(motivo);

/// <summary>
/// Teclado y mouse simulados. Antes de cada evento comprueba F8, F10 y que el juego sea la ventana activa;
/// lo que quede presionado se suelta en cuanto algo de eso falla.
/// </summary>
internal sealed unsafe class Entrada
{
    /// <summary>Scan codes del teclado US: no dependen de la distribución del teclado de Windows.</summary>
    public static readonly IReadOnlyDictionary<string, ushort> ScanCodes = new Dictionary<string, ushort>
    {
        ["ENTER"] = 0x1C, ["W"] = 0x11, ["A"] = 0x1E, ["S"] = 0x1F, ["D"] = 0x20, ["P"] = 0x19,
    };

    private readonly Juego _juego;
    private readonly Teclas _teclas;
    private readonly Lock _lock = new();
    private readonly HashSet<ushort> _presionadas = [];
    private bool _botonPresionado;

    public Entrada(Juego juego, Teclas teclas)
    {
        _juego = juego;
        _teclas = teclas;
        _teclas.AlParar += SoltarTodo;
        _teclas.AlPausar += SoltarTodo;
    }

    /// <summary>Espera a que el juego esté activo y sin pausa; falla si pasa el plazo o se pulsa F8.</summary>
    public void EsperarListo(TimeSpan plazo)
    {
        var limite = DateTime.UtcNow + plazo;
        while (!Listo())
        {
            if (_teclas.Detenido)
                throw new EntradaCancelada("parado con F8");
            if (DateTime.UtcNow >= limite)
                throw new EntradaCancelada(_teclas.Pausado ? "en pausa (F10)" : "Limbus no se activó a tiempo");
            Thread.Sleep(50);
        }
    }

    public void Clic(int x, int y)
    {
        var p = _juego.APantalla(x, y);
        int vx = Win32.GetSystemMetrics(76), vy = Win32.GetSystemMetrics(77);
        int vw = Win32.GetSystemMetrics(78), vh = Win32.GetSystemMetrics(79);
        // SendInput absoluto usa 0..65535 sobre todo el escritorio virtual (todos los monitores).
        var mover = new Win32.MouseInput
        {
            Dx = (int)((p.X - vx) * 65535L / Math.Max(vw - 1, 1)),
            Dy = (int)((p.Y - vy) * 65535L / Math.Max(vh - 1, 1)),
            Flags = Win32.MouseMove | Win32.MouseAbsoluto | Win32.MouseEscritorioVirtual,
        };
        Enviar(Mouse(mover));
        Thread.Sleep(60);
        Enviar(Mouse(new Win32.MouseInput { Flags = Win32.MouseIzqAbajo }), () => _botonPresionado = true);
        Thread.Sleep(60);
        Enviar(Mouse(new Win32.MouseInput { Flags = Win32.MouseIzqArriba }), () => _botonPresionado = false, soltando: true);
    }

    public void Tecla(string nombre)
    {
        if (!ScanCodes.TryGetValue(nombre.ToUpperInvariant(), out ushort scan))
            throw new ArgumentException($"tecla desconocida: {nombre}. Válidas: {string.Join(", ", ScanCodes.Keys)}");
        Enviar(Teclado(scan, arriba: false), () => _presionadas.Add(scan));
        Thread.Sleep(60);
        Enviar(Teclado(scan, arriba: true), () => _presionadas.Remove(scan), soltando: true);
    }

    /// <summary>Suelta toda tecla y botón presionado. Se llama al parar, pausar o perder el foco.</summary>
    public void SoltarTodo()
    {
        lock (_lock)
            SoltarDentroDelLock();
    }

    /// <summary>No lanza: corre también en el hilo de F8/F10, que no debe caerse.</summary>
    private void SoltarDentroDelLock()
    {
        foreach (ushort scan in _presionadas)
            Mandar(Teclado(scan, arriba: true));
        _presionadas.Clear();
        if (_botonPresionado)
            Mandar(Mouse(new Win32.MouseInput { Flags = Win32.MouseIzqArriba }));
        _botonPresionado = false;
    }

    private bool Listo() => !_teclas.Detenido && !_teclas.Pausado && _juego.EsActiva();

    /// <summary>Soltar sí se permite aunque ya no esté listo: dejar algo presionado es peor.</summary>
    private void Enviar(Win32.Input entrada, Action? registrar = null, bool soltando = false)
    {
        lock (_lock)
        {
            if (!soltando && !Listo())
            {
                SoltarDentroDelLock();
                throw new EntradaCancelada(_teclas.Detenido ? "parado con F8"
                    : _teclas.Pausado ? "en pausa (F10)" : "Limbus dejó de ser la ventana activa");
            }
            if (!Mandar(entrada))
            {
                SoltarDentroDelLock();
                throw new InvalidOperationException("Windows rechazó la entrada (SendInput devolvió 0)");
            }
            registrar?.Invoke();
        }
    }

    private static bool Mandar(Win32.Input entrada) => Win32.SendInput(1, &entrada, sizeof(Win32.Input)) == 1;

    private static Win32.Input Mouse(Win32.MouseInput m) =>
        new() { Type = Win32.InputMouse, U = new Win32.InputUnion { Mouse = m } };

    private static Win32.Input Teclado(ushort scan, bool arriba) => new()
    {
        Type = Win32.InputTeclado,
        U = new Win32.InputUnion
        {
            Teclado = new Win32.KeybdInput { Scan = scan, Flags = Win32.TeclaScanCode | (arriba ? Win32.TeclaArriba : 0) },
        },
    };
}

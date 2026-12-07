namespace Vulpes.Control;

/// <summary>La ventana del juego: dónde está, si está activa y cómo pasar coordenadas del cuadro a la pantalla.</summary>
internal sealed class Juego
{
    public nint Hwnd { get; }

    private Juego(nint hwnd) => Hwnd = hwnd;

    public static Juego Buscar(string titulo)
    {
        var juego = Encontrar(titulo) ?? throw new InvalidOperationException($"no encuentro la ventana \"{titulo}\"");
        if (juego.ElevacionIncompatible)
            throw new InvalidOperationException(
                "el juego corre como administrador y Vulpes no: Windows bloquearía las entradas. Abre ambos igual.");
        return juego;
    }

    /// <summary>La ventana con ese título, o null; no valida nada más.</summary>
    public static Juego? Encontrar(string titulo)
    {
        nint hwnd = Win32.FindWindowW(null, titulo);
        return hwnd == 0 ? null : new Juego(hwnd);
    }

    /// <summary>El juego corre elevado y Vulpes no: Windows descartaría las entradas sin avisar.</summary>
    public bool ElevacionIncompatible => EsElevado() && !EsElevado(Win32.GetCurrentProcess());

    public bool Minimizada => Win32.IsIconic(Hwnd);

    public (int Ancho, int Alto) AreaCliente =>
        Win32.GetClientRect(Hwnd, out var r) ? (r.Right, r.Bottom) : (0, 0);

    /// <summary>Idioma del teclado activo en el hilo del juego (LANGID).</summary>
    public ushort IdiomaTeclado
    {
        get
        {
            uint hilo = Win32.GetWindowThreadProcessId(Hwnd, out _);
            return (ushort)(Win32.GetKeyboardLayout(hilo) & 0xFFFF);
        }
    }

    public bool EsActiva() => Win32.GetForegroundWindow() == Hwnd && !Win32.IsIconic(Hwnd);

    /// <summary>
    /// Píxel del cuadro capturado a coordenadas de pantalla. Hoy el cuadro es el área cliente sin escalar, así que
    /// basta sumar su origen; cuando vf_capture normalice a 1920×1080 habrá que deshacer esa escala aquí.
    /// </summary>
    public Win32.Point APantalla(int x, int y)
    {
        if (!Win32.GetClientRect(Hwnd, out var r) || r.Right <= 0 || r.Bottom <= 0)
            throw new InvalidOperationException("no se pudo leer el área cliente del juego");
        if (x < 0 || y < 0 || x >= r.Right || y >= r.Bottom)
            throw new ArgumentOutOfRangeException(nameof(x), $"({x}, {y}) fuera del área de juego {r.Right}×{r.Bottom}");
        var p = new Win32.Point { X = x, Y = y };
        if (!Win32.ClientToScreen(Hwnd, ref p))
            throw new InvalidOperationException("no se pudo convertir a coordenadas de pantalla");
        return p;
    }

    private bool EsElevado()
    {
        Win32.GetWindowThreadProcessId(Hwnd, out uint pid);
        const uint ConsultaLimitada = 0x1000;
        nint proceso = Win32.OpenProcess(ConsultaLimitada, false, pid);
        if (proceso == 0)
            return true; // Sin permiso para preguntar: casi siempre es porque corre elevado.
        try { return EsElevado(proceso); }
        finally { Win32.CloseHandle(proceso); }
    }

    private static bool EsElevado(nint proceso)
    {
        const uint TokenQuery = 0x8;
        const int TokenElevation = 20;
        if (!Win32.OpenProcessToken(proceso, TokenQuery, out nint token))
            return false;
        try { return Win32.GetTokenInformation(token, TokenElevation, out int elevado, sizeof(int), out _) && elevado != 0; }
        finally { Win32.CloseHandle(token); }
    }
}

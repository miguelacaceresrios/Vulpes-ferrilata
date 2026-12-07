namespace Vulpes.Control;

/// <summary>La ventana del juego: dónde está, si está activa y cómo pasar coordenadas del cuadro a la pantalla.</summary>
internal sealed class Juego
{
    public nint Hwnd { get; }

    private Juego(nint hwnd) => Hwnd = hwnd;

    public static Juego Buscar(string titulo)
    {
        nint hwnd = Win32.FindWindowW(null, titulo);
        if (hwnd == 0)
            throw new InvalidOperationException($"no encuentro la ventana \"{titulo}\"");
        var juego = new Juego(hwnd);
        if (juego.EsElevado() && !EsElevado(Win32.GetCurrentProcess()))
            throw new InvalidOperationException(
                "el juego corre como administrador y Vulpes no: Windows bloquearía las entradas. Abre ambos igual.");
        return juego;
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

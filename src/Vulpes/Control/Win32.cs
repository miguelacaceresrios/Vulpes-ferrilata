using System.Runtime.InteropServices;

namespace Vulpes.Control;

/// <summary>Las funciones de Windows que usa el control. Nada lee memoria ni toca el proceso del juego.</summary>
internal static unsafe partial class Win32
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Msg { public nint Hwnd; public uint Message; public nuint WParam; public nint LParam; public uint Time; public Point Pt; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MouseInput { public int Dx, Dy; public uint MouseData, Flags, Time; public nuint ExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    public struct KeybdInput { public ushort Vk, Scan; public uint Flags, Time; public nuint ExtraInfo; }

    [StructLayout(LayoutKind.Explicit)]
    public struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeybdInput Teclado;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Input { public uint Type; public InputUnion U; }

    public const uint InputMouse = 0, InputTeclado = 1;
    public const uint MouseMove = 0x1, MouseIzqAbajo = 0x2, MouseIzqArriba = 0x4, MouseRueda = 0x800;
    public const uint MouseAbsoluto = 0x8000, MouseEscritorioVirtual = 0x4000;
    public const uint TeclaArriba = 0x2, TeclaScanCode = 0x8;
    public const uint WmHotkey = 0x0312, WmQuit = 0x0012, ModNoRepeat = 0x4000;
    public const uint VkF8 = 0x77, VkF9 = 0x78, VkF10 = 0x79;
    public const uint SonidoOk = 0x40, SonidoAviso = 0x30; // MB_ICONINFORMATION, MB_ICONWARNING

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint FindWindowW(string? clase, string titulo);

    [LibraryImport("user32.dll")]
    public static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetClientRect(nint hwnd, out Rect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ClientToScreen(nint hwnd, ref Point punto);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsIconic(nint hwnd);

    [LibraryImport("user32.dll")]
    public static partial uint GetWindowThreadProcessId(nint hwnd, out uint pid);

    [LibraryImport("user32.dll")]
    public static partial int GetSystemMetrics(int indice);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool RegisterHotKey(nint hwnd, int id, uint modificadores, uint vk);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnregisterHotKey(nint hwnd, int id);

    [LibraryImport("user32.dll")]
    public static partial int GetMessageW(out Msg msg, nint hwnd, uint min, uint max);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PostThreadMessageW(uint hilo, uint msg, nuint wParam, nint lParam);

    [LibraryImport("user32.dll", SetLastError = true)]
    public static partial uint SendInput(uint cuantos, Input* entradas, int tamano);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetProcessDpiAwarenessContext(nint contexto);

    [LibraryImport("kernel32.dll")]
    public static partial uint GetCurrentThreadId();

    [LibraryImport("kernel32.dll")]
    public static partial nint OpenProcess(uint acceso, [MarshalAs(UnmanagedType.Bool)] bool heredar, uint pid);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(nint handle);

    [LibraryImport("kernel32.dll")]
    public static partial nint GetCurrentProcess();

    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool OpenProcessToken(nint proceso, uint acceso, out nint token);

    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetTokenInformation(nint token, int clase, out int valor, int tamano, out int devuelto);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool MessageBeep(uint tipo);

    /// <summary>Distribución de teclado del hilo; la palabra baja es el idioma (LANGID).</summary>
    [LibraryImport("user32.dll")]
    public static partial nint GetKeyboardLayout(uint hilo);
}

namespace Vulpes.Control;

/// <summary>
/// F8 para y F10 pausa o reanuda, desde cualquier ventana; opcionalmente F9 pide una captura. RegisterHotKey entrega los avisos a la cola de
/// mensajes del hilo que los registró, así que este hilo existe solo para esperarlos.
/// </summary>
internal sealed class Teclas : IDisposable
{
    private const int IdParar = 1, IdPausa = 2, IdCaptura = 3;
    private readonly bool _conCaptura;
    private readonly Thread _hilo;
    private readonly ManualResetEventSlim _listo = new();
    private uint _idHilo;
    private string? _error;
    private volatile bool _detenido, _pausado;

    /// <summary>Se llama desde el hilo de las teclas al pulsar F8, F10 o F9, antes de cambiar nada más.</summary>
    public event Action? AlParar, AlPausar, AlCapturar;

    public bool Detenido => _detenido;
    public bool Pausado => _pausado;

    public Teclas(bool conCaptura = false)
    {
        _conCaptura = conCaptura;
        _hilo = new Thread(Bucle) { IsBackground = true, Name = "vulpes-teclas" };
        _hilo.Start();
        _listo.Wait();
        if (_error is not null)
            throw new InvalidOperationException(_error);
    }

    private void Bucle()
    {
        _idHilo = Win32.GetCurrentThreadId();
        // Sin F8 no hay forma segura de parar: si otra aplicación ya la tomó, no se arranca.
        if (!Win32.RegisterHotKey(0, IdParar, Win32.ModNoRepeat, Win32.VkF8))
            _error = "no se pudo registrar F8: otra aplicación la está usando";
        else if (!Win32.RegisterHotKey(0, IdPausa, Win32.ModNoRepeat, Win32.VkF10))
            _error = "no se pudo registrar F10: otra aplicación la está usando";
        else if (_conCaptura && !Win32.RegisterHotKey(0, IdCaptura, Win32.ModNoRepeat, Win32.VkF9))
            _error = "no se pudo registrar F9: otra aplicación la está usando";
        _listo.Set();
        if (_error is not null)
        {
            Win32.UnregisterHotKey(0, IdParar);
            Win32.UnregisterHotKey(0, IdPausa);
            return;
        }

        while (Win32.GetMessageW(out var msg, 0, 0, 0) > 0)
        {
            if (msg.Message != Win32.WmHotkey)
                continue;
            if ((int)msg.WParam == IdParar)
            {
                _detenido = true;
                AlParar?.Invoke();
            }
            else if ((int)msg.WParam == IdPausa)
            {
                _pausado = !_pausado;
                if (_pausado)
                    AlPausar?.Invoke();
            }
            else if ((int)msg.WParam == IdCaptura)
            {
                AlCapturar?.Invoke();
            }
        }
        Win32.UnregisterHotKey(0, IdParar);
        Win32.UnregisterHotKey(0, IdPausa);
        Win32.UnregisterHotKey(0, IdCaptura);
    }

    public void Dispose()
    {
        if (_error is null)
            Win32.PostThreadMessageW(_idHilo, Win32.WmQuit, 0, 0);
        _hilo.Join(TimeSpan.FromSeconds(1));
        _listo.Dispose();
    }
}

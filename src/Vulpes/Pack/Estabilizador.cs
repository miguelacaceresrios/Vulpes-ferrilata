namespace Vulpes.Pack;

/// <summary>
/// Decide cuándo una pantalla es "la actual": la misma identificación durante al menos <see cref="Quieto"/>
/// y en al menos dos cuadros. Las transiciones y animaciones dan cuadros sueltos de otra pantalla o de
/// "desconocido"; actuar sobre uno de esos es lo que hace fallar un clic. Idea tomada de wait_freezes
/// de MaaFramework, pero aplicada al estado y no a los píxeles, que cambian siempre.
/// </summary>
public sealed class Estabilizador(TimeSpan quieto)
{
    private string? _candidato;
    private TimeSpan _desde;
    private int _cuadros;

    public TimeSpan Quieto { get; } = quieto;

    /// <summary>La última pantalla que se confirmó como estable, o null si aún ninguna.</summary>
    public string? Estable { get; private set; }

    /// <summary>
    /// Registra lo identificado en el instante <paramref name="ahora"/>. Devuelve la pantalla si en esta
    /// observación pasó a ser estable y es distinta de la anterior estable; si no, null.
    /// </summary>
    public string? Observar(string pantalla, TimeSpan ahora)
    {
        if (pantalla != _candidato)
        {
            _candidato = pantalla;
            _desde = ahora;
            _cuadros = 1;
            return null;
        }
        _cuadros++;
        if (_cuadros < 2 || ahora - _desde < Quieto || pantalla == Estable)
            return null;
        Estable = pantalla;
        return pantalla;
    }

    /// <summary>Olvida todo; útil tras enviar una acción, cuando la pantalla anterior ya no vale.</summary>
    public void Reiniciar()
    {
        _candidato = null;
        _cuadros = 0;
        Estable = null;
    }
}

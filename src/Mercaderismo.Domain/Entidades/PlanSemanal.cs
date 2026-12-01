using Mercaderismo.Domain.Enumeraciones;

namespace Mercaderismo.Domain.Entidades;

/// <summary>Asignación: qué mercaderista debe visitar qué local en qué fecha.</summary>
public class PlanSemanal
{
    public long Id { get; set; }
    public string Mercaderista { get; set; } = string.Empty;
    public long LocalId { get; set; }
    public DateOnly FechaPlaneada { get; set; }
    public EstadoVisita Estado { get; set; } = EstadoVisita.Pendiente;

    /// <summary>
    /// Es verdadero desde que se registra la entrada hasta que se registra la salida. Es independiente
    /// del texto del estado: dice si, al reabrir el punto, hay que volver a pedir la salida.
    /// </summary>
    public bool SalidaPendiente { get; set; }

    public string? CreadoPor { get; set; }

    /// <summary>Crea una asignación nueva: siempre empieza Pendiente y sin salida pendiente.</summary>
    public static PlanSemanal Crear(string mercaderista, long localId, DateOnly fecha, string creadoPor) => new()
    {
        Mercaderista = mercaderista,
        LocalId = localId,
        FechaPlaneada = fecha,
        Estado = EstadoVisita.Pendiente,
        SalidaPendiente = false,
        CreadoPor = creadoPor
    };

    /// <summary>
    /// Un analista aprueba una marcación fuera de rango: la visita se da por hecha. Ya no se le pide
    /// la salida al mercaderista si todavía no la había marcado.
    /// </summary>
    public void CerrarComoRealizada()
    {
        Estado = EstadoVisita.Realizada;
        SalidaPendiente = false;
    }

    /// <summary>Un analista rechaza una marcación fuera de rango (sospechosa): la visita no cuenta como hecha.</summary>
    public void MarcarNoRealizada()
    {
        Estado = EstadoVisita.NoRealizada;
        SalidaPendiente = false;
    }

    /// <summary>
    /// Regla central del negocio: cómo cambia la visita después de una marcación.
    ///  - Fuera del margen (en entrada o salida): PorRevisar, para que un analista lo revise.
    ///  - Entrada válida: EnCurso (falta la salida).
    ///  - Salida válida: Realizada (la visita está completa).
    /// </summary>
    public void AplicarMarcacion(TipoMarcacion tipo, bool validada)
    {
        var esSalida = tipo == TipoMarcacion.Salida;

        Estado = !validada
            ? EstadoVisita.PorRevisar
            : esSalida ? EstadoVisita.Realizada : EstadoVisita.EnCurso;

        SalidaPendiente = !esSalida;
    }
}

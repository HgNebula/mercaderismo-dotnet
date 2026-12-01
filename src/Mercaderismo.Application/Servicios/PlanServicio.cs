using Mercaderismo.Application.Abstracciones;
using Mercaderismo.Application.Dtos;

namespace Mercaderismo.Application.Servicios;

/// <summary>Consultas del plan de un mercaderista. "Hoy" siempre es la fecha de Ecuador.</summary>
public class PlanServicio(IPlanRepositorio planes, TimeProvider reloj)
{
    /// <summary>Los puntos que le tocan hoy.</summary>
    public Task<IReadOnlyList<PlanConLocalDto>> HoyAsync(string mercaderista, CancellationToken ct)
    {
        var hoy = HoraEcuador.Hoy(reloj);
        return planes.PorRangoAsync(mercaderista, hoy, hoy, ct);
    }

    /// <summary>Todos los puntos de la semana actual (lunes a domingo), para el mapa.</summary>
    public Task<IReadOnlyList<PlanConLocalDto>> SemanaAsync(string mercaderista, CancellationToken ct)
    {
        var lunes = HoraEcuador.LunesDeLaSemana(HoraEcuador.Hoy(reloj));
        return planes.PorRangoAsync(mercaderista, lunes, lunes.AddDays(6), ct);
    }

    /// <summary>Puntos de semanas anteriores (pantalla Historial, solo lectura).</summary>
    public Task<IReadOnlyList<PlanConLocalDto>> HistorialAsync(string mercaderista, CancellationToken ct)
    {
        var lunes = HoraEcuador.LunesDeLaSemana(HoraEcuador.Hoy(reloj));
        return planes.HistorialAsync(mercaderista, lunes, ct);
    }
}

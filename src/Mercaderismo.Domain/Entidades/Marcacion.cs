using Mercaderismo.Domain.Enumeraciones;
using Mercaderismo.Domain.Servicios;

namespace Mercaderismo.Domain.Entidades;

/// <summary>
/// Registro de que un mercaderista llegó (o salió) de un local: ubicación real del GPS más una foto,
/// comparada contra la ubicación esperada del local.
/// </summary>
public class Marcacion
{
    public long Id { get; private set; }
    public long? PlanId { get; private set; }
    public TipoMarcacion Tipo { get; private set; }
    public string Mercaderista { get; private set; } = string.Empty;
    public long LocalId { get; private set; }
    public double LatitudReal { get; private set; }
    public double LongitudReal { get; private set; }
    public double DistanciaMetros { get; private set; }
    public bool Validada { get; private set; }
    public string? Justificacion { get; private set; }
    public string? FotoArchivo { get; private set; }
    /// <summary>Cuándo LLEGÓ la marcación al servidor (UTC). Es la hora del servidor: no se puede falsear desde el teléfono.</summary>
    public DateTime CreadoEn { get; private set; }

    /// <summary>
    /// Identificador que la app genera al marcar. Si la marcación se reenvía (porque la respuesta se perdió y la app no sabe
    /// si llegó), el servidor reconoce el mismo identificador y NO la guarda dos veces (idempotencia). Único por mercaderista.
    /// </summary>
    public Guid? ClienteId { get; private set; }

    /// <summary>La hora (UTC) que decía el teléfono al tomar la marcación; solo existe si la app la envía (marcaciones sin conexión).</summary>
    public DateTime? CapturadoEn { get; private set; }

    /// <summary>La hora de captura no es creíble (en el futuro o demasiado antigua): un analista debe revisarla.</summary>
    public bool RelojSospechoso { get; private set; }

    /// <summary>Necesita la mirada de un analista: quedó fuera de rango o la hora del teléfono es sospechosa.</summary>
    public bool RequiereRevision => !Validada || RelojSospechoso;

    /// <summary>Revisión de un analista cuando la marcación quedó fuera de rango ("OK" o "SOSPECHOSA").</summary>
    public string? Revision { get; private set; }

    public string? RevisadoPor { get; private set; }

    private Marcacion() { } // lo usa el ORM al leer de la base

    /// <summary>
    /// Crea una marcación calculando la distancia al local y si es válida. La justificación solo se
    /// conserva si estaba fuera de rango: si se envió estando dentro, se descarta.
    /// </summary>
    public static Marcacion Registrar(
        string mercaderista, TipoMarcacion tipo, long? planId, Local local,
        double latitudReal, double longitudReal, string? justificacion, string? fotoArchivo, DateTime ahoraUtc,
        Guid? clienteId = null, DateTime? capturadoEnUtc = null)
    {
        var distancia = Geolocalizacion.DistanciaMetros(latitudReal, longitudReal, local.Latitud, local.Longitud);
        var validada = Geolocalizacion.EstaDentroDelMargen(distancia);

        return new Marcacion
        {
            Mercaderista = mercaderista,
            Tipo = tipo,
            PlanId = planId,
            LocalId = local.Id,
            LatitudReal = latitudReal,
            LongitudReal = longitudReal,
            DistanciaMetros = Math.Round(distancia, 1),
            Validada = validada,
            Justificacion = validada ? null : justificacion,
            FotoArchivo = fotoArchivo,
            CreadoEn = ahoraUtc,
            ClienteId = clienteId,
            CapturadoEn = capturadoEnUtc,
            RelojSospechoso = capturadoEnUtc is { } capturado && RelojDelDispositivo.EsSospechosa(capturado, ahoraUtc)
        };
    }

    /// <summary>Un analista revisa una marcación dudosa.</summary>
    public void Revisar(string resultado, string revisadoPor)
    {
        if (resultado is not ("OK" or "SOSPECHOSA"))
            throw new ArgumentException("La revisión debe ser OK o SOSPECHOSA.", nameof(resultado));

        Revision = resultado;
        RevisadoPor = revisadoPor;
    }
}

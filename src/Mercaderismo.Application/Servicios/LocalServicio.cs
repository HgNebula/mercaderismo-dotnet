using Mercaderismo.Application.Abstracciones;
using Mercaderismo.Application.Dtos;
using Mercaderismo.Application.Excepciones;
using Mercaderismo.Domain.Entidades;

namespace Mercaderismo.Application.Servicios;

/// <summary>Administración de los puntos de venta (locales) por parte del analista.</summary>
public class LocalServicio(ILocalRepositorio locales, IUnidadDeTrabajo unidadDeTrabajo)
{
    public async Task<IReadOnlyList<LocalDto>> ListarAsync(CancellationToken ct) =>
        (await locales.ListarAsync(ct)).Select(ADto).ToList();

    public async Task<LocalDto> CrearAsync(SolicitudLocal solicitud, CancellationToken ct)
    {
        // El código se guarda siempre en mayúsculas y sin espacios en los bordes: "pdv-01 " y "PDV-01" son el mismo.
        var codigo = solicitud.Codigo?.Trim().ToUpperInvariant();
        var nombre = solicitud.Nombre?.Trim();
        var ciudad = solicitud.Ciudad?.Trim();
        var direccion = solicitud.Direccion?.Trim() ?? string.Empty;

        if (string.IsNullOrEmpty(codigo) || codigo.Length > 30)
            throw new ReglaDeNegocioException("El código es obligatorio (máximo 30 caracteres)");
        if (string.IsNullOrEmpty(nombre) || nombre.Length > 150)
            throw new ReglaDeNegocioException("El nombre es obligatorio (máximo 150 caracteres)");
        if (string.IsNullOrEmpty(ciudad) || ciudad.Length > 80)
            throw new ReglaDeNegocioException("La ciudad es obligatoria (máximo 80 caracteres)");
        if (direccion.Length > 250)
            throw new ReglaDeNegocioException("La dirección no puede pasar de 250 caracteres");

        if (double.IsNaN(solicitud.Latitud) || double.IsNaN(solicitud.Longitud)
            || solicitud.Latitud is < -90 or > 90 || solicitud.Longitud is < -180 or > 180)
            throw new ReglaDeNegocioException("Las coordenadas no son válidas");

        // (0, 0) es un punto en pleno océano: casi seguro significa «no se llenó», y el geofence lo volvería
        // imposible de cumplir para cualquier mercaderista.
        if (solicitud.Latitud == 0 && solicitud.Longitud == 0)
            throw new ReglaDeNegocioException("Las coordenadas (0, 0) no son una ubicación real");

        if (await locales.ExisteCodigoAsync(codigo, ct))
            throw new ConflictoException($"Ya existe un local con el código {codigo}");

        var local = new Local
        {
            Codigo = codigo, Nombre = nombre, Ciudad = ciudad, Direccion = direccion,
            Latitud = solicitud.Latitud, Longitud = solicitud.Longitud
        };
        locales.Agregar(local);
        await unidadDeTrabajo.GuardarCambiosAsync(ct);   // aquí SQL Server asigna el Id
        return ADto(local);
    }

    private static LocalDto ADto(Local l) => new(l.Id, l.Codigo, l.Nombre, l.Ciudad, l.Direccion, l.Latitud, l.Longitud);
}

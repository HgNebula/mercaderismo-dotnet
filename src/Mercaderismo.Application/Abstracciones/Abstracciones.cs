using Mercaderismo.Application.Dtos;
using Mercaderismo.Domain.Entidades;

namespace Mercaderismo.Application.Abstracciones;

// Estas son las "puertas" que los casos de uso necesitan del mundo exterior. Application solo define
// la forma (la interfaz); Infrastructure pone la implementación real (SQL Server, JWT, archivos...).
// Por eso las reglas se pueden probar con implementaciones falsas, sin base de datos.

public interface IUsuarioRepositorio
{
    Task<Usuario?> ObtenerPorUsernameAsync(string username, CancellationToken ct);

    /// <summary>Los mercaderistas activos (para elegir a quién asignar una ruta).</summary>
    Task<IReadOnlyList<Usuario>> ListarMercaderistasActivosAsync(CancellationToken ct);
}

public interface ILocalRepositorio
{
    Task<Local?> ObtenerAsync(long id, CancellationToken ct);
    Task<IReadOnlyList<Local>> ListarAsync(CancellationToken ct);
    Task<bool> ExisteCodigoAsync(string codigo, CancellationToken ct);

    /// <summary>Marca el local para guardarlo (se guarda con <see cref="IUnidadDeTrabajo"/>).</summary>
    void Agregar(Local local);
}

public interface IPlanRepositorio
{
    /// <summary>Trae el plan para modificarlo (el cambio se guarda con <see cref="IUnidadDeTrabajo"/>).</summary>
    Task<PlanSemanal?> ObtenerAsync(long id, CancellationToken ct);

    /// <summary>Puntos del mercaderista entre dos fechas (ambas incluidas), con los datos del local.</summary>
    Task<IReadOnlyList<PlanConLocalDto>> PorRangoAsync(string mercaderista, DateOnly desde, DateOnly hasta, CancellationToken ct);

    /// <summary>Puntos del mercaderista anteriores a una fecha, del más reciente al más antiguo.</summary>
    Task<IReadOnlyList<PlanConLocalDto>> HistorialAsync(string mercaderista, DateOnly antesDe, CancellationToken ct);

    // ---- Para el panel de administración ----

    /// <summary>Planes de todos los mercaderistas entre dos fechas, por páginas, con los nombres ya resueltos.</summary>
    Task<PaginaDto<PlanAdminDto>> ListarAdminAsync(DateOnly desde, DateOnly hasta, int pagina, int tamano, CancellationToken ct);

    /// <summary>Planes ya existentes de un local en un rango (sirve para detectar choques antes de crear).</summary>
    Task<IReadOnlyList<PlanSemanal>> DeLocalEnRangoAsync(long localId, DateOnly desde, DateOnly hasta, CancellationToken ct);

    void Agregar(PlanSemanal plan);
    void Eliminar(PlanSemanal plan);
}

public interface IMarcacionRepositorio
{
    void Agregar(Marcacion marcacion);
    Task<IReadOnlyList<Marcacion>> DeMercaderistaAsync(string mercaderista, CancellationToken ct);

    /// <summary>La marcación que ese mercaderista ya envió con ese identificador (para no guardar un reintento dos veces).</summary>
    Task<Marcacion?> ObtenerPorClienteAsync(string mercaderista, Guid clienteId, CancellationToken ct);

    // ---- Para el panel de administración ----

    /// <summary>Trae la marcación para modificarla (la revisión se guarda con <see cref="IUnidadDeTrabajo"/>).</summary>
    Task<Marcacion?> ObtenerAsync(long id, CancellationToken ct);

    /// <summary>¿Ese plan ya tiene alguna marcación? Si la tiene, no se puede editar ni borrar.</summary>
    Task<bool> ExistePorPlanAsync(long planId, CancellationToken ct);

    /// <summary>Marcaciones fuera de rango que aún nadie revisó, de la más reciente a la más antigua.</summary>
    Task<PaginaDto<MarcacionAdminDto>> PorRevisarAsync(int pagina, int tamano, CancellationToken ct);
}

/// <summary>Guarda de una sola vez (y de forma atómica) todos los cambios pendientes: o se guardan todos, o ninguno.</summary>
public interface IUnidadDeTrabajo
{
    Task GuardarCambiosAsync(CancellationToken ct);
}

public interface IHasherContrasena
{
    string Hashear(string contrasena);
    bool Verificar(string contrasena, string hash);

    /// <summary>Hash de relleno para gastar el mismo tiempo cuando el usuario no existe (no revela qué usuarios hay).</summary>
    string HashDeRelleno { get; }
}

public interface IGeneradorToken
{
    string Generar(Usuario usuario);
}

/// <summary>Una foto abierta para leerla (quien la recibe debe cerrar el <see cref="Contenido"/>).</summary>
public record FotoAbierta(Stream Contenido, string ContentType);

public interface IAlmacenFotos
{
    /// <summary>Guarda la foto y devuelve el nombre de archivo con el que quedó.</summary>
    Task<string> GuardarAsync(Stream contenido, string contentType, CancellationToken ct);

    /// <summary>Abre una foto ya guardada; devuelve null si no existe o el nombre no es uno generado por el servidor.</summary>
    Task<FotoAbierta?> AbrirAsync(string nombre, CancellationToken ct);
}

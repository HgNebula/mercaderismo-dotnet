using System.Data;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Mercaderismo.Application.Abstracciones;
using Mercaderismo.Application.Dtos;
using Mercaderismo.Domain.Entidades;
using Mercaderismo.Domain.Enumeraciones;

namespace Mercaderismo.Infrastructure.Persistencia;

public class UsuarioRepositorio(AppDbContext db) : IUsuarioRepositorio
{
    public Task<Usuario?> ObtenerPorUsernameAsync(string username, CancellationToken ct) =>
        db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Username == username, ct);

    public async Task<IReadOnlyList<Usuario>> ListarMercaderistasActivosAsync(CancellationToken ct) =>
        await db.Usuarios.AsNoTracking()
            .Where(u => u.Activo && u.Rol == Rol.Mercaderista)
            .OrderBy(u => u.Nombre)
            .ToListAsync(ct);
}

public class LocalRepositorio(AppDbContext db) : ILocalRepositorio
{
    public Task<Local?> ObtenerAsync(long id, CancellationToken ct) =>
        db.Locales.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, ct);

    public async Task<IReadOnlyList<Local>> ListarAsync(CancellationToken ct) =>
        await db.Locales.AsNoTracking().OrderBy(l => l.Nombre).ToListAsync(ct);

    public Task<bool> ExisteCodigoAsync(string codigo, CancellationToken ct) =>
        db.Locales.AnyAsync(l => l.Codigo == codigo, ct);

    public void Agregar(Local local) => db.Locales.Add(local);
}

/// <summary>
/// Combina las dos herramientas a propósito:
///  - Entity Framework para traer UN plan y modificarlo (escritura, con seguimiento de cambios).
///  - Dapper + procedimientos almacenados para las listas de lectura (rápido y con el SQL en la base).
/// </summary>
public class PlanRepositorio(AppDbContext db) : IPlanRepositorio
{
    public Task<PlanSemanal?> ObtenerAsync(long id, CancellationToken ct) =>
        db.Planes.FirstOrDefaultAsync(p => p.Id == id, ct);   // con seguimiento: sus cambios se guardan con la unidad de trabajo

    public async Task<IReadOnlyList<PlanConLocalDto>> PorRangoAsync(string mercaderista, DateOnly desde, DateOnly hasta, CancellationToken ct)
    {
        var parametros = new DynamicParameters();
        parametros.Add("Mercaderista", mercaderista, DbType.String, size: 50);
        parametros.Add("Desde", desde.ToDateTime(TimeOnly.MinValue), DbType.Date);
        parametros.Add("Hasta", hasta.ToDateTime(TimeOnly.MinValue), DbType.Date);
        return await db.EjecutarListaAsync<PlanConLocalDto>("dbo.usp_PlanPorRango", parametros, ct);
    }

    public async Task<IReadOnlyList<PlanConLocalDto>> HistorialAsync(string mercaderista, DateOnly antesDe, CancellationToken ct)
    {
        var parametros = new DynamicParameters();
        parametros.Add("Mercaderista", mercaderista, DbType.String, size: 50);
        parametros.Add("AntesDe", antesDe.ToDateTime(TimeOnly.MinValue), DbType.Date);
        return await db.EjecutarListaAsync<PlanConLocalDto>("dbo.usp_PlanHistorial", parametros, ct);
    }

    public Task<PaginaDto<PlanAdminDto>> ListarAdminAsync(DateOnly desde, DateOnly hasta, int pagina, int tamano, CancellationToken ct)
    {
        var parametros = new DynamicParameters();
        parametros.Add("Desde", desde.ToDateTime(TimeOnly.MinValue), DbType.Date);
        parametros.Add("Hasta", hasta.ToDateTime(TimeOnly.MinValue), DbType.Date);
        return db.EjecutarPaginaAsync<PlanAdminDto>("dbo.usp_PlanesAdmin", parametros, pagina, tamano, ct);
    }

    public async Task<IReadOnlyList<PlanSemanal>> DeLocalEnRangoAsync(long localId, DateOnly desde, DateOnly hasta, CancellationToken ct) =>
        await db.Planes.Where(p => p.LocalId == localId && p.FechaPlaneada >= desde && p.FechaPlaneada <= hasta).ToListAsync(ct);

    public void Agregar(PlanSemanal plan) => db.Planes.Add(plan);

    public void Eliminar(PlanSemanal plan) => db.Planes.Remove(plan);
}

public class MarcacionRepositorio(AppDbContext db) : IMarcacionRepositorio
{
    public void Agregar(Marcacion marcacion) => db.Marcaciones.Add(marcacion);

    public async Task<IReadOnlyList<Marcacion>> DeMercaderistaAsync(string mercaderista, CancellationToken ct) =>
        await db.Marcaciones.AsNoTracking()
            .Where(m => m.Mercaderista == mercaderista)
            .OrderByDescending(m => m.CreadoEn)
            .ToListAsync(ct);

    public Task<Marcacion?> ObtenerPorClienteAsync(string mercaderista, Guid clienteId, CancellationToken ct) =>
        db.Marcaciones.AsNoTracking().FirstOrDefaultAsync(m => m.Mercaderista == mercaderista && m.ClienteId == clienteId, ct);

    public Task<Marcacion?> ObtenerAsync(long id, CancellationToken ct) =>
        db.Marcaciones.FirstOrDefaultAsync(m => m.Id == id, ct);   // con seguimiento: la revisión se guarda con la unidad de trabajo

    public Task<bool> ExistePorPlanAsync(long planId, CancellationToken ct) =>
        db.Marcaciones.AnyAsync(m => m.PlanId == planId, ct);

    public Task<PaginaDto<MarcacionAdminDto>> PorRevisarAsync(int pagina, int tamano, CancellationToken ct) =>
        db.EjecutarPaginaAsync<MarcacionAdminDto>("dbo.usp_MarcacionesPorRevisar", new DynamicParameters(), pagina, tamano, ct);
}

/// <summary>Ayudas para ejecutar procedimientos almacenados con Dapper sobre la conexión (y transacción) del DbContext.</summary>
internal static class DapperConDbContext
{
    /// <summary>Procedimiento que devuelve una lista.</summary>
    public static async Task<IReadOnlyList<T>> EjecutarListaAsync<T>(this AppDbContext db, string procedimiento, DynamicParameters parametros, CancellationToken ct)
    {
        // Se reutiliza la conexión del DbContext: Dapper y EF comparten la misma conexión y transacción.
        var filas = await db.Database.GetDbConnection().QueryAsync<T>(Comando(db, procedimiento, parametros, ct));
        return filas.ToList();
    }

    /// <summary>
    /// Procedimiento paginado: devuelve DOS resultados (primero el total, luego solo la página pedida).
    /// Dapper los lee con <c>QueryMultiple</c>. Aquí se agregan los parámetros de paginación.
    /// </summary>
    public static async Task<PaginaDto<T>> EjecutarPaginaAsync<T>(
        this AppDbContext db, string procedimiento, DynamicParameters parametros, int pagina, int tamano, CancellationToken ct)
    {
        parametros.Add("Salto", (pagina - 1) * tamano, DbType.Int32);
        parametros.Add("Tamano", tamano, DbType.Int32);

        await using var lector = await db.Database.GetDbConnection().QueryMultipleAsync(Comando(db, procedimiento, parametros, ct));
        var total = await lector.ReadSingleAsync<long>();
        var items = (await lector.ReadAsync<T>()).ToList();
        return new PaginaDto<T>(items, pagina, (int)Math.Ceiling(total / (double)tamano), total);
    }

    private static CommandDefinition Comando(AppDbContext db, string procedimiento, DynamicParameters parametros, CancellationToken ct) =>
        new(procedimiento, parametros, db.Database.CurrentTransaction?.GetDbTransaction(),
            commandType: CommandType.StoredProcedure, cancellationToken: ct);
}

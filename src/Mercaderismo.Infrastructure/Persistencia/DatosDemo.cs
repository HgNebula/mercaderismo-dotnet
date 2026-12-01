using Microsoft.EntityFrameworkCore;
using Mercaderismo.Application;
using Mercaderismo.Application.Abstracciones;
using Mercaderismo.Domain.Entidades;
using Mercaderismo.Domain.Enumeraciones;

namespace Mercaderismo.Infrastructure.Persistencia;

/// <summary>
/// Datos de EJEMPLO para desarrollo (usuarios, locales y un plan semanal). Solo se siembran en el entorno
/// Development y únicamente si la base está vacía. Son datos inventados: no hay nada del sistema real.
/// Las coordenadas son aproximadas, de zonas de Guayaquil.
/// </summary>
public static class DatosDemo
{
    public static async Task SembrarAsync(AppDbContext db, IHasherContrasena hasher, TimeProvider reloj, CancellationToken ct = default)
    {
        if (await db.Usuarios.AnyAsync(ct)) return;

        db.Usuarios.AddRange(
            Usuario("admin", "admin1234", "Administrador Demo", Rol.Admin, hasher),
            Usuario("analista", "analista1234", "Analista Demo", Rol.Analista, hasher),
            Usuario("merca_test", "test1234", "Mercaderista Prueba", Rol.Mercaderista, hasher));

        var locales = new[]
        {
            new Local { Codigo = "DEMO-001", Nombre = "Tienda Demo Norte", Ciudad = "Guayaquil", Direccion = "Av. Principal, zona norte", Latitud = -2.1553, Longitud = -79.8921 },
            new Local { Codigo = "DEMO-002", Nombre = "Tienda Demo Centro", Ciudad = "Guayaquil", Direccion = "Centro de la ciudad", Latitud = -2.1900, Longitud = -79.8800 },
            new Local { Codigo = "DEMO-003", Nombre = "Tienda Demo Sur", Ciudad = "Guayaquil", Direccion = "Zona sur", Latitud = -2.2200, Longitud = -79.9050 },
            new Local { Codigo = "DEMO-004", Nombre = "Tienda Demo Oeste", Ciudad = "Guayaquil", Direccion = "Vía a la costa", Latitud = -2.1700, Longitud = -79.9500 },
        };
        db.Locales.AddRange(locales);
        await db.SaveChangesAsync(ct);

        var hoy = HoraEcuador.Hoy(reloj);
        var lunes = HoraEcuador.LunesDeLaSemana(hoy);

        PlanSemanal Plan(Local local, DateOnly fecha, EstadoVisita estado = EstadoVisita.Pendiente) =>
            new() { Mercaderista = "merca_test", LocalId = local.Id, FechaPlaneada = fecha, Estado = estado, CreadoPor = "admin" };

        db.Planes.AddRange(
            Plan(locales[0], hoy),
            Plan(locales[1], hoy),
            Plan(locales[2], hoy.AddDays(1)),
            Plan(locales[3], lunes),                                   // un punto de esta semana
            Plan(locales[0], lunes.AddDays(-7), EstadoVisita.Realizada),   // historial: semana anterior
            Plan(locales[1], lunes.AddDays(-6), EstadoVisita.PorRevisar),
            Plan(locales[2], lunes.AddDays(-5), EstadoVisita.NoRealizada));
        await db.SaveChangesAsync(ct);
    }

    private static Usuario Usuario(string username, string clave, string nombre, Rol rol, IHasherContrasena hasher) =>
        new() { Username = username, PasswordHash = hasher.Hashear(clave), Nombre = nombre, Rol = rol, Activo = true };
}

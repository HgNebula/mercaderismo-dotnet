using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mercaderismo.Application.Abstracciones;
using Mercaderismo.Infrastructure.Almacenamiento;
using Mercaderismo.Infrastructure.Persistencia;
using Mercaderismo.Infrastructure.Seguridad;

namespace Mercaderismo.Infrastructure;

public static class DependencyInjection
{
    public const string NombreCadenaDeConexion = "Mercaderismo";

    /// <summary>Registra todo lo técnico (base de datos, seguridad, archivos). Se llama una vez desde Program.cs.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection servicios, IConfiguration configuracion)
    {
        var cadena = configuracion.GetConnectionString(NombreCadenaDeConexion)
                     ?? throw new InvalidOperationException($"Falta la cadena de conexión '{NombreCadenaDeConexion}'.");

        servicios.AddDbContext<AppDbContext>(o => o.UseSqlServer(cadena));
        servicios.AddScoped<IUnidadDeTrabajo>(sp => sp.GetRequiredService<AppDbContext>());
        servicios.AddScoped<IUsuarioRepositorio, UsuarioRepositorio>();
        servicios.AddScoped<ILocalRepositorio, LocalRepositorio>();
        servicios.AddScoped<IPlanRepositorio, PlanRepositorio>();
        servicios.AddScoped<IMarcacionRepositorio, MarcacionRepositorio>();

        servicios.Configure<JwtOpciones>(configuracion.GetSection(JwtOpciones.Seccion));
        servicios.AddSingleton<IHasherContrasena, BCryptHasher>();
        servicios.AddSingleton<IGeneradorToken, GeneradorTokenJwt>();

        servicios.Configure<AlmacenamientoOpciones>(configuracion.GetSection(AlmacenamientoOpciones.Seccion));
        servicios.AddSingleton<IAlmacenFotos, AlmacenFotosLocal>();

        servicios.AddSingleton(TimeProvider.System);
        return servicios;
    }
}

using System.Globalization;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Localization;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Serilog;
using Mercaderismo.Api;
using Mercaderismo.Application;
using Mercaderismo.Application.Abstracciones;
using Mercaderismo.Infrastructure;
using Mercaderismo.Infrastructure.Persistencia;
using Mercaderismo.Infrastructure.Seguridad;

Log.Logger = new LoggerConfiguration().WriteTo.Console().CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // ---- Registros (logs): consola + archivo diario en la carpeta logs/ ----
    builder.Host.UseSerilog((contexto, servicios, config) => config
        .ReadFrom.Configuration(contexto.Configuration)
        .Enrich.FromLogContext()
        .WriteTo.Console()
        .WriteTo.File("logs/api-.log", rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14));

    // ---- Capas de la aplicación ----
    builder.Services.AddApplication();
    builder.Services.AddInfrastructure(builder.Configuration);

    // ---- Autenticación con JWT ----
    var jwt = builder.Configuration.GetSection(JwtOpciones.Seccion).Get<JwtOpciones>() ?? new JwtOpciones();
    if (jwt.Clave.Length < 32)
        throw new InvalidOperationException(
            "Falta Jwt:Clave o es demasiado corta (mínimo 32 caracteres). En desarrollo: " +
            "dotnet user-secrets set \"Jwt:Clave\" \"<texto aleatorio largo>\" --project src/Mercaderismo.Api");

    builder.Services
        .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(opciones =>
        {
            opciones.MapInboundClaims = false;   // dejar los nombres de claim tal cual ("sub", "role")
            opciones.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwt.Emisor,
                ValidateAudience = true,
                ValidAudience = jwt.Audiencia,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Clave)),
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromMinutes(1),
                NameClaimType = "sub",
                RoleClaimType = "role"
            };
        });
    // Política «Panel»: solo ADMIN o ANALISTA. Los controladores del panel la piden con [Authorize(Policy = "Panel")];
    // así la lista de roles permitidos vive en un solo lugar y no repetida en cada controlador.
    builder.Services.AddAuthorizationBuilder()
        .AddPolicy("Panel", politica => politica.RequireRole("ADMIN", "ANALISTA"));

    // ---- Límite de intentos de login (contra fuerza bruta) ----
    builder.Services.AddRateLimiter(opciones =>
    {
        opciones.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        opciones.AddPolicy("login", contexto => RateLimitPartition.GetFixedWindowLimiter(
            contexto.Connection.RemoteIpAddress?.ToString() ?? "desconocida",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
    });

    // ---- CORS: qué páginas web pueden llamar a esta API desde el navegador (el frontend de Angular) ----
    var origenesPermitidos = builder.Configuration.GetSection("Cors:Origenes").Get<string[]>() ?? ["http://localhost:4200"];
    builder.Services.AddCors(o => o.AddPolicy("Frontend", p => p
        .WithOrigins(origenesPermitidos)
        .AllowAnyHeader()
        .AllowAnyMethod()));

    // ---- Cultura invariante ----
    // Sin esto, ASP.NET lee los números con la cultura del SERVIDOR: en un Windows en español "-2.1553" se
    // interpretaría como -21553 (el punto como separador de miles) y las coordenadas serían inválidas.
    // El contrato de la API es siempre con punto decimal, sin importar el idioma del servidor ni del cliente.
    builder.Services.Configure<RequestLocalizationOptions>(opciones =>
    {
        opciones.DefaultRequestCulture = new RequestCulture(CultureInfo.InvariantCulture);
        opciones.SupportedCultures = [CultureInfo.InvariantCulture];
        opciones.SupportedUICultures = [CultureInfo.InvariantCulture];
        opciones.RequestCultureProviders.Clear();   // ignora Accept-Language y cookies: siempre invariante
    });

    builder.Services.AddExceptionHandler<ManejadorDeErrores>();
    builder.Services.AddProblemDetails();
    builder.Services.AddControllers();

    // ---- Documentación interactiva (Swagger / OpenAPI) ----
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(opciones =>
    {
        opciones.SwaggerDoc("v1", new OpenApiInfo
        {
            Title = "Mercaderismo API",
            Version = "v1",
            Description = "API del sistema de mercaderismo: login, plan semanal y marcaciones con validación de ubicación."
        });
        opciones.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Pega aquí el token que devuelve /api/mobile/auth/login (sin la palabra Bearer)."
        });
        opciones.AddSecurityRequirement(documento => new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", documento)] = []
        });
    });

    var app = builder.Build();

    // ---- Base de datos: en desarrollo se migra sola y se siembran datos de ejemplo ----
    if (app.Configuration.GetValue<bool>("Base:MigrarAlIniciar"))
    {
        Migrador.Ejecutar(app.Configuration.GetConnectionString(Mercaderismo.Infrastructure.DependencyInjection.NombreCadenaDeConexion)!);

        if (app.Environment.IsDevelopment())
        {
            using var alcance = app.Services.CreateScope();
            await DatosDemo.SembrarAsync(
                alcance.ServiceProvider.GetRequiredService<AppDbContext>(),
                alcance.ServiceProvider.GetRequiredService<IHasherContrasena>(),
                alcance.ServiceProvider.GetRequiredService<TimeProvider>());
        }
    }

    // ---- Canalización de cada petición (el orden importa) ----
    app.UseRequestLocalization();
    app.UseExceptionHandler();
    app.UseSerilogRequestLogging();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }
    else
    {
        app.UseHsts();
        app.UseHttpsRedirection();
    }

    app.UseCors("Frontend");
    app.UseRateLimiter();
    app.UseAuthentication();
    app.UseAuthorization();
    app.MapControllers();

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "La API no pudo iniciar");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

/// <summary>Necesario para que los proyectos de pruebas puedan arrancar la API en memoria.</summary>
public partial class Program;

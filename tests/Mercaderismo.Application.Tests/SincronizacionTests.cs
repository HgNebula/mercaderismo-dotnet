using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Mercaderismo.Application.Abstracciones;
using Mercaderismo.Application.Dtos;
using Mercaderismo.Application.Excepciones;
using Mercaderismo.Application.Servicios;
using Mercaderismo.Domain.Entidades;
using Mercaderismo.Domain.Enumeraciones;

namespace Mercaderismo.Application.Tests;

// Marcaciones hechas SIN conexión: la app las guarda en el teléfono y las envía después, posiblemente varias veces.
// Aquí se prueba lo que el servidor debe garantizar: no duplicar y no creerle a ciegas la hora al teléfono.

public class MarcacionSinConexionServicioTests
{
    private readonly ILocalRepositorio _locales = Substitute.For<ILocalRepositorio>();
    private readonly IPlanRepositorio _planes = Substitute.For<IPlanRepositorio>();
    private readonly IMarcacionRepositorio _marcaciones = Substitute.For<IMarcacionRepositorio>();
    private readonly IAlmacenFotos _fotos = Substitute.For<IAlmacenFotos>();
    private readonly IUnidadDeTrabajo _uow = Substitute.For<IUnidadDeTrabajo>();
    // Jueves 3/12/2026, 15:00 UTC
    private static readonly DateTimeOffset Ahora = new(2026, 12, 3, 15, 0, 0, TimeSpan.Zero);
    private readonly FakeTimeProvider _reloj = new(Ahora);
    private readonly MarcacionServicio _servicio;

    private static readonly Local Tienda = new() { Id = 7, Codigo = "PDV-007", Nombre = "Tienda", Latitud = -2.17, Longitud = -79.92 };

    public MarcacionSinConexionServicioTests()
    {
        _locales.ObtenerAsync(7, default).Returns(Tienda);
        _fotos.GuardarAsync(Arg.Any<Stream>(), Arg.Any<string>(), default).Returns("foto.jpg");
        _servicio = new MarcacionServicio(_locales, _planes, _marcaciones, _fotos, _uow, _reloj);
    }

    private static Stream Foto() => new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, 0x4A, 0x46, 0x49, 0x46, 0, 1]);

    private static SolicitudMarcacion Solicitud(Guid? clienteId = null, DateTimeOffset? capturadoEn = null, double? latitud = null) =>
        new(7, 1, "ENTRADA", latitud ?? Tienda.Latitud, Tienda.Longitud, "tráfico", clienteId, capturadoEn);

    private PlanSemanal Plan()
    {
        var plan = new PlanSemanal { Id = 1, Mercaderista = "merca_test", LocalId = 7, FechaPlaneada = new DateOnly(2026, 12, 3) };
        _planes.ObtenerAsync(1, default).Returns(plan);
        return plan;
    }

    private static Marcacion MarcacionYaGuardada(Guid id, double latitud = -2.17) =>
        Marcacion.Registrar("merca_test", TipoMarcacion.Entrada, 1, Tienda, latitud, -79.92, null, "vieja.jpg", Ahora.UtcDateTime.AddMinutes(-30), id, null);

    // ---- reintentos (idempotencia) ----

    [Fact]
    public async Task Un_reintento_con_el_mismo_identificador_no_guarda_nada_y_responde_como_la_primera_vez()
    {
        var id = Guid.NewGuid();
        _marcaciones.ObtenerPorClienteAsync("merca_test", id, default).Returns(MarcacionYaGuardada(id));

        var r = await _servicio.RegistrarAsync("merca_test", Solicitud(id), Foto(), "image/jpeg", default);

        Assert.True(r.Exito);
        Assert.True(r.Duplicada);
        Assert.True(r.Validada);
        Assert.Equal("ENTRADA", r.Tipo);
        // Lo importante: ni foto, ni marcación nueva, ni cambio de plan, ni guardado
        await _fotos.DidNotReceive().GuardarAsync(Arg.Any<Stream>(), Arg.Any<string>(), default);
        _marcaciones.DidNotReceive().Agregar(Arg.Any<Marcacion>());
        await _uow.DidNotReceive().GuardarCambiosAsync(default);
    }

    [Fact]
    public async Task Un_reintento_de_una_marcacion_fuera_de_rango_devuelve_el_mismo_resultado_de_la_original()
    {
        var id = Guid.NewGuid();
        _marcaciones.ObtenerPorClienteAsync("merca_test", id, default).Returns(MarcacionYaGuardada(id, latitud: -2.18));

        var r = await _servicio.RegistrarAsync("merca_test", Solicitud(id), Foto(), "image/jpeg", default);

        Assert.True(r.Duplicada);
        Assert.False(r.Validada);
        Assert.True(r.DistanciaMetros > 200);
    }

    [Fact]
    public async Task La_primera_vez_se_guarda_con_su_identificador()
    {
        var id = Guid.NewGuid();
        Plan();

        var r = await _servicio.RegistrarAsync("merca_test", Solicitud(id), Foto(), "image/jpeg", default);

        Assert.False(r.Duplicada);
        _marcaciones.Received(1).Agregar(Arg.Is<Marcacion>(m => m.ClienteId == id));
        await _uow.Received(1).GuardarCambiosAsync(default);
    }

    [Fact]
    public async Task Si_dos_reintentos_llegan_a_la_vez_el_perdedor_recibe_la_respuesta_del_ganador_en_vez_de_un_error()
    {
        var id = Guid.NewGuid();
        Plan();
        // Al comprobar todavía no existe; al guardar, la base rechaza (UNIQUE) porque el otro se adelantó; al volver a buscar, ya está.
        _marcaciones.ObtenerPorClienteAsync("merca_test", id, default).Returns(null, MarcacionYaGuardada(id));
        _uow.GuardarCambiosAsync(default).Returns(Task.FromException(new ConflictoException("Esta marcación ya fue recibida")));

        var r = await _servicio.RegistrarAsync("merca_test", Solicitud(id), Foto(), "image/jpeg", default);

        Assert.True(r.Duplicada);
    }

    [Fact]
    public async Task Un_conflicto_sin_marcacion_ganadora_visible_sigue_siendo_error()
    {
        var id = Guid.NewGuid();
        Plan();
        _marcaciones.ObtenerPorClienteAsync("merca_test", id, default).Returns((Marcacion?)null);
        _uow.GuardarCambiosAsync(default).Returns(Task.FromException(new ConflictoException("otro choque")));

        await Assert.ThrowsAsync<ConflictoException>(() => _servicio.RegistrarAsync("merca_test", Solicitud(id), Foto(), "image/jpeg", default));
    }

    [Fact]
    public async Task Sin_identificador_un_conflicto_se_propaga_sin_intentar_nada_mas()
    {
        Plan();
        _uow.GuardarCambiosAsync(default).Returns(Task.FromException(new ConflictoException("x")));

        await Assert.ThrowsAsync<ConflictoException>(() => _servicio.RegistrarAsync("merca_test", Solicitud(), Foto(), "image/jpeg", default));
        await _marcaciones.DidNotReceive().ObtenerPorClienteAsync(Arg.Any<string>(), Arg.Any<Guid>(), default);
    }

    // ---- la hora del teléfono ----

    [Fact]
    public async Task Una_marcacion_tomada_hace_dos_horas_sin_conexion_es_creible_y_conserva_su_hora()
    {
        var plan = Plan();
        var capturada = Ahora.AddHours(-2);

        var r = await _servicio.RegistrarAsync("merca_test", Solicitud(capturadoEn: capturada), Foto(), "image/jpeg", default);

        Assert.False(r.RelojSospechoso);
        Assert.Equal("Entrada registrada correctamente", r.Mensaje);
        Assert.Equal(EstadoVisita.EnCurso, plan.Estado);
        _marcaciones.Received(1).Agregar(Arg.Is<Marcacion>(m => m.CapturadoEn == capturada.UtcDateTime && m.CreadoEn == Ahora.UtcDateTime));
    }

    [Fact]
    public async Task Una_hora_en_el_futuro_deja_la_visita_por_revisar_aunque_este_en_el_local()
    {
        var plan = Plan();

        var r = await _servicio.RegistrarAsync("merca_test", Solicitud(capturadoEn: Ahora.AddDays(1)), Foto(), "image/jpeg", default);

        Assert.True(r.Validada);
        Assert.True(r.RelojSospechoso);
        Assert.Contains("pendiente de revisión", r.Mensaje);
        Assert.Equal(EstadoVisita.PorRevisar, plan.Estado);
    }

    [Fact]
    public async Task Una_marcacion_de_hace_cinco_dias_tambien_es_sospechosa()
    {
        var plan = Plan();

        var r = await _servicio.RegistrarAsync("merca_test", Solicitud(capturadoEn: Ahora.AddDays(-5)), Foto(), "image/jpeg", default);

        Assert.True(r.RelojSospechoso);
        Assert.Equal(EstadoVisita.PorRevisar, plan.Estado);
    }

    [Fact]
    public async Task Fuera_de_rango_y_con_hora_sospechosa_avisa_de_las_dos_cosas()
    {
        Plan();

        var r = await _servicio.RegistrarAsync(
            "merca_test", Solicitud(capturadoEn: Ahora.AddDays(1), latitud: Tienda.Latitud + 0.0045), Foto(), "image/jpeg", default);

        Assert.False(r.Validada);
        Assert.True(r.RelojSospechoso);
        Assert.Contains("máximo permitido: 200m", r.Mensaje);
        Assert.Contains("hora de tu teléfono", r.Mensaje);
    }

    [Fact]
    public async Task La_app_actual_que_no_manda_hora_ni_identificador_sigue_funcionando()
    {
        var plan = Plan();

        var r = await _servicio.RegistrarAsync("merca_test", Solicitud(), Foto(), "image/jpeg", default);

        Assert.True(r.Validada);
        Assert.False(r.RelojSospechoso);
        Assert.False(r.Duplicada);
        Assert.Equal(EstadoVisita.EnCurso, plan.Estado);
    }
}

public class RevisionDeRelojSospechosoTests
{
    [Fact]
    public async Task Un_analista_puede_aprobar_una_marcacion_dentro_del_margen_si_la_hora_era_sospechosa()
    {
        var marcaciones = Substitute.For<IMarcacionRepositorio>();
        var planes = Substitute.For<IPlanRepositorio>();
        var uow = Substitute.For<IUnidadDeTrabajo>();
        var servicio = new MarcacionAdminServicio(marcaciones, planes, Substitute.For<IAlmacenFotos>(), uow);

        var tienda = new Local { Id = 10, Latitud = -2.17, Longitud = -79.9 };
        var ahora = new DateTime(2026, 12, 3, 15, 0, 0, DateTimeKind.Utc);
        var marcacion = Marcacion.Registrar("merca_test", TipoMarcacion.Entrada, 5, tienda, -2.17, -79.9, null, "f.jpg", ahora,
            Guid.NewGuid(), ahora.AddDays(2));   // dentro del margen, pero con la hora en el futuro
        marcaciones.ObtenerAsync(1, default).Returns(marcacion);
        var plan = PlanSemanal.Crear("merca_test", 10, new DateOnly(2026, 12, 3), "analista");
        plan.AplicarMarcacion(TipoMarcacion.Entrada, validada: false);
        planes.ObtenerAsync(5, default).Returns(plan);

        Assert.True(marcacion.Validada);
        Assert.True(marcacion.RelojSospechoso);

        var r = await servicio.RevisarAsync(1, "OK", "analista", default);

        Assert.Equal("REALIZADA", r.EstadoDelPlan);
        await uow.Received(1).GuardarCambiosAsync(default);
    }
}

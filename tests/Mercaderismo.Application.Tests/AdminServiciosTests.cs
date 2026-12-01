using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Mercaderismo.Application.Abstracciones;
using Mercaderismo.Application.Dtos;
using Mercaderismo.Application.Excepciones;
using Mercaderismo.Application.Servicios;
using Mercaderismo.Domain.Entidades;
using Mercaderismo.Domain.Enumeraciones;

namespace Mercaderismo.Application.Tests;

// Pruebas del panel de administración. Igual que las otras: implementaciones FALSAS de la base de datos y
// los archivos, así se comprueban solo las reglas (¿se rechaza?, ¿se guarda?, ¿cuántas veces?).

public class PanelLoginTests
{
    private readonly IUsuarioRepositorio _usuarios = Substitute.For<IUsuarioRepositorio>();
    private readonly IHasherContrasena _hasher = Substitute.For<IHasherContrasena>();
    private readonly IGeneradorToken _tokens = Substitute.For<IGeneradorToken>();
    private readonly AutenticacionServicio _servicio;

    public PanelLoginTests()
    {
        _hasher.HashDeRelleno.Returns("relleno");
        _hasher.Verificar(Arg.Any<string>(), "hash-real").Returns(true);
        _tokens.Generar(Arg.Any<Usuario>()).Returns("token");
        _servicio = new AutenticacionServicio(_usuarios, _hasher, _tokens);
    }

    private void Existe(Rol rol) =>
        _usuarios.ObtenerPorUsernameAsync("u", default).Returns(new Usuario { Username = "u", PasswordHash = "hash-real", Nombre = "U", Rol = rol, Activo = true });

    [Theory]
    [InlineData(Rol.Admin)]
    [InlineData(Rol.Analista)]
    public async Task Admin_y_analista_entran_al_panel(Rol rol)
    {
        Existe(rol);

        var r = await _servicio.IniciarSesionPanelAsync("u", "x", default);

        Assert.True(r.Exito);
        Assert.Equal("token", r.Token);
    }

    [Fact]
    public async Task Un_mercaderista_no_entra_al_panel()
    {
        Existe(Rol.Mercaderista);

        await Assert.ThrowsAsync<AccesoDenegadoException>(() => _servicio.IniciarSesionPanelAsync("u", "x", default));
    }

    [Fact]
    public async Task Un_analista_no_entra_por_el_login_de_la_app_movil()
    {
        Existe(Rol.Analista);

        await Assert.ThrowsAsync<AccesoDenegadoException>(() => _servicio.IniciarSesionMovilAsync("u", "x", default));
    }
}

public class LocalServicioTests
{
    private readonly ILocalRepositorio _locales = Substitute.For<ILocalRepositorio>();
    private readonly IUnidadDeTrabajo _uow = Substitute.For<IUnidadDeTrabajo>();
    private readonly LocalServicio _servicio;

    public LocalServicioTests() => _servicio = new LocalServicio(_locales, _uow);

    private static SolicitudLocal Valida(string codigo = "pdv-77") =>
        new(codigo, "Tienda Nueva", "GUAYAQUIL", "Av. Siempre Viva 123", -2.17, -79.9);

    [Fact]
    public async Task Crea_el_local_con_el_codigo_normalizado_en_mayusculas()
    {
        var dto = await _servicio.CrearAsync(Valida("  pdv-77 "), default);

        Assert.Equal("PDV-77", dto.Codigo);
        _locales.Received(1).Agregar(Arg.Is<Local>(l => l.Codigo == "PDV-77" && l.Nombre == "Tienda Nueva"));
        await _uow.Received(1).GuardarCambiosAsync(default);
    }

    [Fact]
    public async Task Un_codigo_repetido_es_un_conflicto_y_no_guarda()
    {
        _locales.ExisteCodigoAsync("PDV-77", default).Returns(true);

        await Assert.ThrowsAsync<ConflictoException>(() => _servicio.CrearAsync(Valida(), default));
        await _uow.DidNotReceive().GuardarCambiosAsync(default);
    }

    [Theory]
    [InlineData(null, "n", "c")]
    [InlineData("", "n", "c")]
    [InlineData("c", "  ", "c")]
    [InlineData("c", "n", null)]
    public async Task Faltan_datos_obligatorios(string? codigo, string? nombre, string? ciudad)
    {
        var solicitud = new SolicitudLocal(codigo, nombre, ciudad, "dir", -2.1, -79.9);

        await Assert.ThrowsAsync<ReglaDeNegocioException>(() => _servicio.CrearAsync(solicitud, default));
    }

    [Theory]
    [InlineData(91, 0.5)]
    [InlineData(-91, 0.5)]
    [InlineData(10, 181)]
    [InlineData(double.NaN, 10)]
    [InlineData(0, 0)]       // (0, 0) = punto en el océano: casi seguro «no se llenó»
    public async Task Coordenadas_invalidas_se_rechazan(double lat, double lng)
    {
        var solicitud = new SolicitudLocal("X", "N", "C", "D", lat, lng);

        await Assert.ThrowsAsync<ReglaDeNegocioException>(() => _servicio.CrearAsync(solicitud, default));
    }
}

public class PlanAdminServicioTests
{
    private readonly IPlanRepositorio _planes = Substitute.For<IPlanRepositorio>();
    private readonly ILocalRepositorio _locales = Substitute.For<ILocalRepositorio>();
    private readonly IUsuarioRepositorio _usuarios = Substitute.For<IUsuarioRepositorio>();
    private readonly IMarcacionRepositorio _marcaciones = Substitute.For<IMarcacionRepositorio>();
    private readonly IUnidadDeTrabajo _uow = Substitute.For<IUnidadDeTrabajo>();
    private readonly FakeTimeProvider _reloj = new(new DateTimeOffset(2026, 12, 3, 15, 0, 0, TimeSpan.Zero)); // jueves 3/12/2026 en Ecuador
    private readonly PlanAdminServicio _servicio;

    private static readonly Usuario Merca = new() { Id = 1, Username = "merca_test", Nombre = "Mercaderista Prueba", Rol = Rol.Mercaderista, Activo = true };
    private static readonly Local Tienda = new() { Id = 10, Codigo = "PDV-10", Nombre = "Tienda Diez", Ciudad = "GYE", Latitud = -2.17, Longitud = -79.9 };

    public PlanAdminServicioTests()
    {
        _servicio = new PlanAdminServicio(_planes, _locales, _usuarios, _marcaciones, _uow, _reloj);
        _usuarios.ObtenerPorUsernameAsync("merca_test", default).Returns(Merca);
        _usuarios.ObtenerPorUsernameAsync("otra", default).Returns(new Usuario { Username = "otra", Nombre = "Otra Persona", Rol = Rol.Mercaderista, Activo = true });
        _locales.ObtenerAsync(10, default).Returns(Tienda);
        OcupadosEnElLocal(); // por defecto, nada ocupado
    }

    private void OcupadosEnElLocal(params PlanSemanal[] planes) =>
        _planes.DeLocalEnRangoAsync(10, Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), default).Returns((IReadOnlyList<PlanSemanal>)planes);

    private static PlanSemanal Plan(long id, string mercaderista, DateOnly fecha) =>
        new() { Id = id, Mercaderista = mercaderista, LocalId = 10, FechaPlaneada = fecha };

    // ---- crear uno ----

    [Fact]
    public async Task Crear_asigna_el_punto_y_guarda_una_vez()
    {
        var dto = await _servicio.CrearAsync(new SolicitudPlan("merca_test", 10, new DateOnly(2026, 12, 5)), "analista", default);

        Assert.Equal("PENDIENTE", dto.Estado);
        Assert.Equal("2026-12-05", dto.FechaPlaneada);
        Assert.Equal("Tienda Diez", dto.LocalNombre);
        _planes.Received(1).Agregar(Arg.Is<PlanSemanal>(p => p.Mercaderista == "merca_test" && p.LocalId == 10 && p.CreadoPor == "analista"));
        await _uow.Received(1).GuardarCambiosAsync(default);
    }

    [Fact]
    public async Task Crear_un_dia_que_ya_tiene_visita_es_conflicto_y_dice_con_quien()
    {
        OcupadosEnElLocal(Plan(5, "otra", new DateOnly(2026, 12, 5)));

        var error = await Assert.ThrowsAsync<ConflictoException>(
            () => _servicio.CrearAsync(new SolicitudPlan("merca_test", 10, new DateOnly(2026, 12, 5)), "analista", default));

        Assert.Contains("2026-12-05", error.Message);
        Assert.Contains("Otra Persona", error.Message);
        await _uow.DidNotReceive().GuardarCambiosAsync(default);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("fantasma")]
    public async Task Crear_con_mercaderista_vacio_o_inexistente_es_error_de_regla(string? mercaderista)
    {
        await Assert.ThrowsAsync<ReglaDeNegocioException>(
            () => _servicio.CrearAsync(new SolicitudPlan(mercaderista, 10, new DateOnly(2026, 12, 5)), "analista", default));
    }

    [Theory]
    [InlineData(Rol.Analista, true)]       // no se asigna una ruta a un analista
    [InlineData(Rol.Mercaderista, false)]  // ni a un mercaderista desactivado
    public async Task Crear_solo_a_mercaderistas_activos(Rol rol, bool activo)
    {
        _usuarios.ObtenerPorUsernameAsync("x", default).Returns(new Usuario { Username = "x", Rol = rol, Activo = activo });

        await Assert.ThrowsAsync<ReglaDeNegocioException>(
            () => _servicio.CrearAsync(new SolicitudPlan("x", 10, new DateOnly(2026, 12, 5)), "analista", default));
    }

    [Fact]
    public async Task Crear_en_un_local_inexistente_es_404()
    {
        await Assert.ThrowsAsync<NoEncontradoException>(
            () => _servicio.CrearAsync(new SolicitudPlan("merca_test", 999, new DateOnly(2026, 12, 5)), "analista", default));
    }

    // ---- rango (vista previa / confirmar) ----

    private static SolicitudRango Rango(bool confirmar, string inicio = "2026-12-01", string fin = "2026-12-05") =>
        new("merca_test", 10, DateOnly.Parse(inicio), DateOnly.Parse(fin), confirmar);

    [Fact]
    public async Task Rango_en_vista_previa_informa_pero_no_escribe_nada()
    {
        OcupadosEnElLocal(Plan(1, "otra", new DateOnly(2026, 12, 2)), Plan(2, "otra", new DateOnly(2026, 12, 4)));

        var r = await _servicio.CrearRangoAsync(Rango(confirmar: false), "analista", default);

        Assert.Equal(["2026-12-01", "2026-12-03", "2026-12-05"], r.FechasACrear);
        Assert.Equal(2, r.FechasConflicto.Count);
        Assert.Equal(new ConflictoDeRango("2026-12-02", "Otra Persona"), r.FechasConflicto[0]);
        Assert.Equal(0, r.Creados);
        _planes.DidNotReceive().Agregar(Arg.Any<PlanSemanal>());
        await _uow.DidNotReceive().GuardarCambiosAsync(default);
    }

    [Fact]
    public async Task Rango_confirmado_crea_solo_los_dias_libres_y_guarda_una_sola_vez()
    {
        OcupadosEnElLocal(Plan(1, "otra", new DateOnly(2026, 12, 2)), Plan(2, "otra", new DateOnly(2026, 12, 4)));

        var r = await _servicio.CrearRangoAsync(Rango(confirmar: true), "analista", default);

        Assert.Equal(3, r.Creados);
        Assert.Equal(2, r.FechasConflicto.Count);
        _planes.Received(3).Agregar(Arg.Any<PlanSemanal>());
        await _uow.Received(1).GuardarCambiosAsync(default);   // una sola transacción: todo o nada
    }

    [Theory]
    [InlineData("2026-12-05", "2026-12-01")]   // fin antes que inicio
    [InlineData("2026-01-01", "2027-01-02")]   // más de un año
    public async Task Rango_invalido_es_error_de_regla(string inicio, string fin)
    {
        await Assert.ThrowsAsync<ReglaDeNegocioException>(() => _servicio.CrearRangoAsync(Rango(true, inicio, fin), "analista", default));
        _planes.DidNotReceive().Agregar(Arg.Any<PlanSemanal>());
    }

    // ---- actualizar ----

    [Fact]
    public async Task Actualizar_un_plan_con_marcacion_es_conflicto()
    {
        _planes.ObtenerAsync(5, default).Returns(Plan(5, "merca_test", new DateOnly(2026, 12, 5)));
        _marcaciones.ExistePorPlanAsync(5, default).Returns(true);

        await Assert.ThrowsAsync<ConflictoException>(
            () => _servicio.ActualizarAsync(5, new SolicitudPlanCambio(null, null, new DateOnly(2026, 12, 6)), default));
        await _uow.DidNotReceive().GuardarCambiosAsync(default);
    }

    [Fact]
    public async Task Actualizar_la_fecha_a_un_dia_ocupado_es_conflicto()
    {
        var plan = Plan(5, "merca_test", new DateOnly(2026, 12, 5));
        _planes.ObtenerAsync(5, default).Returns(plan);
        OcupadosEnElLocal(plan, Plan(6, "otra", new DateOnly(2026, 12, 6)));

        await Assert.ThrowsAsync<ConflictoException>(
            () => _servicio.ActualizarAsync(5, new SolicitudPlanCambio(null, null, new DateOnly(2026, 12, 6)), default));
    }

    [Fact]
    public async Task Cambiar_solo_el_mercaderista_no_choca_con_el_propio_plan()
    {
        var plan = Plan(5, "otra", new DateOnly(2026, 12, 5));
        _planes.ObtenerAsync(5, default).Returns(plan);
        OcupadosEnElLocal(plan);   // el único «ocupado» es él mismo

        var dto = await _servicio.ActualizarAsync(5, new SolicitudPlanCambio("merca_test", null, null), default);

        Assert.Equal("merca_test", plan.Mercaderista);
        Assert.Equal("merca_test", dto.Mercaderista);
        await _uow.Received(1).GuardarCambiosAsync(default);
    }

    [Fact]
    public async Task Actualizar_un_plan_inexistente_es_404()
    {
        await Assert.ThrowsAsync<NoEncontradoException>(
            () => _servicio.ActualizarAsync(404, new SolicitudPlanCambio(null, null, null), default));
    }

    // ---- eliminar ----

    [Fact]
    public async Task Eliminar_un_plan_sin_marcaciones_lo_borra()
    {
        var plan = Plan(5, "merca_test", new DateOnly(2026, 12, 5));
        _planes.ObtenerAsync(5, default).Returns(plan);

        await _servicio.EliminarAsync(5, default);

        _planes.Received(1).Eliminar(plan);
        await _uow.Received(1).GuardarCambiosAsync(default);
    }

    [Fact]
    public async Task Eliminar_un_plan_con_marcacion_es_conflicto()
    {
        _planes.ObtenerAsync(5, default).Returns(Plan(5, "merca_test", new DateOnly(2026, 12, 5)));
        _marcaciones.ExistePorPlanAsync(5, default).Returns(true);

        await Assert.ThrowsAsync<ConflictoException>(() => _servicio.EliminarAsync(5, default));
        _planes.DidNotReceive().Eliminar(Arg.Any<PlanSemanal>());
    }

    [Fact]
    public async Task Eliminar_un_plan_inexistente_es_404()
    {
        await Assert.ThrowsAsync<NoEncontradoException>(() => _servicio.EliminarAsync(404, default));
    }

    // ---- listar ----

    [Fact]
    public async Task Listar_sin_fechas_usa_siete_dias_atras_y_catorce_adelante_desde_hoy_en_Ecuador()
    {
        await _servicio.ListarAsync(null, null, pagina: 0, default);

        // hoy = 3/12/2026; la página 0 se corrige a 1
        await _planes.Received(1).ListarAdminAsync(new DateOnly(2026, 11, 26), new DateOnly(2026, 12, 17), 1, PlanAdminServicio.TamanoDePagina, default);
    }

    [Fact]
    public async Task Listar_con_el_rango_al_reves_es_error_de_regla()
    {
        await Assert.ThrowsAsync<ReglaDeNegocioException>(
            () => _servicio.ListarAsync(new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 1), 1, default));
    }
}

public class MarcacionAdminServicioTests
{
    private readonly IMarcacionRepositorio _marcaciones = Substitute.For<IMarcacionRepositorio>();
    private readonly IPlanRepositorio _planes = Substitute.For<IPlanRepositorio>();
    private readonly IAlmacenFotos _fotos = Substitute.For<IAlmacenFotos>();
    private readonly IUnidadDeTrabajo _uow = Substitute.For<IUnidadDeTrabajo>();
    private readonly MarcacionAdminServicio _servicio;

    private static readonly Local Tienda = new() { Id = 10, Latitud = -2.17, Longitud = -79.9 };
    private static readonly DateTime Ahora = new(2026, 12, 3, 15, 0, 0, DateTimeKind.Utc);

    public MarcacionAdminServicioTests() => _servicio = new MarcacionAdminServicio(_marcaciones, _planes, _fotos, _uow);

    /// <summary>Una marcación a ~1 km del local: queda fuera del margen de 200 m, o sea «por revisar».</summary>
    private static Marcacion FueraDeRango(long? planId = 5, string? foto = "f.jpg") =>
        Marcacion.Registrar("merca_test", TipoMarcacion.Entrada, planId, Tienda, -2.18, -79.9, "tráfico", foto, Ahora);

    private static Marcacion DentroDelMargen() =>
        Marcacion.Registrar("merca_test", TipoMarcacion.Entrada, 5, Tienda, -2.17, -79.9, null, "f.jpg", Ahora);

    private PlanSemanal PlanPorRevisar()
    {
        var plan = PlanSemanal.Crear("merca_test", 10, new DateOnly(2026, 12, 3), "analista");
        plan.AplicarMarcacion(TipoMarcacion.Entrada, validada: false);
        _planes.ObtenerAsync(5, default).Returns(plan);
        return plan;
    }

    [Fact]
    public async Task Aprobar_marca_OK_y_cierra_la_visita_como_realizada()
    {
        var marcacion = FueraDeRango();
        _marcaciones.ObtenerAsync(1, default).Returns(marcacion);
        var plan = PlanPorRevisar();

        var r = await _servicio.RevisarAsync(1, "OK", "analista", default);

        Assert.Equal("OK", marcacion.Revision);
        Assert.Equal("analista", marcacion.RevisadoPor);
        Assert.Equal(EstadoVisita.Realizada, plan.Estado);
        Assert.False(plan.SalidaPendiente);
        Assert.Equal("REALIZADA", r.EstadoDelPlan);
        await _uow.Received(1).GuardarCambiosAsync(default);   // marcación y plan, en una sola transacción
    }

    [Fact]
    public async Task Rechazar_marca_SOSPECHOSA_y_deja_la_visita_como_no_realizada()
    {
        _marcaciones.ObtenerAsync(1, default).Returns(FueraDeRango());
        var plan = PlanPorRevisar();

        var r = await _servicio.RevisarAsync(1, "sospechosa", "analista", default);   // sin importar mayúsculas

        Assert.Equal("SOSPECHOSA", r.Revision);
        Assert.Equal(EstadoVisita.NoRealizada, plan.Estado);
        Assert.Equal("NO_REALIZADA", r.EstadoDelPlan);
    }

    [Fact]
    public async Task Una_marcacion_sin_plan_se_revisa_sin_tocar_ningun_plan()
    {
        _marcaciones.ObtenerAsync(1, default).Returns(FueraDeRango(planId: null));

        var r = await _servicio.RevisarAsync(1, "OK", "analista", default);

        Assert.Null(r.EstadoDelPlan);
        await _planes.DidNotReceive().ObtenerAsync(Arg.Any<long>(), default);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("TAL VEZ")]
    public async Task Un_resultado_distinto_de_OK_o_SOSPECHOSA_es_error_de_regla(string? resultado)
    {
        await Assert.ThrowsAsync<ReglaDeNegocioException>(() => _servicio.RevisarAsync(1, resultado, "analista", default));
        await _uow.DidNotReceive().GuardarCambiosAsync(default);
    }

    [Fact]
    public async Task Una_marcacion_dentro_del_margen_no_se_revisa()
    {
        _marcaciones.ObtenerAsync(1, default).Returns(DentroDelMargen());

        await Assert.ThrowsAsync<ReglaDeNegocioException>(() => _servicio.RevisarAsync(1, "OK", "analista", default));
        await _uow.DidNotReceive().GuardarCambiosAsync(default);
    }

    [Fact]
    public async Task Una_marcacion_ya_revisada_es_conflicto()
    {
        var marcacion = FueraDeRango();
        marcacion.Revisar("OK", "otro_analista");
        _marcaciones.ObtenerAsync(1, default).Returns(marcacion);

        await Assert.ThrowsAsync<ConflictoException>(() => _servicio.RevisarAsync(1, "SOSPECHOSA", "analista", default));
    }

    [Fact]
    public async Task Revisar_una_marcacion_inexistente_es_404()
    {
        await Assert.ThrowsAsync<NoEncontradoException>(() => _servicio.RevisarAsync(404, "OK", "analista", default));
    }

    // ---- foto ----

    [Fact]
    public async Task La_foto_se_abre_desde_el_almacen()
    {
        _marcaciones.ObtenerAsync(1, default).Returns(FueraDeRango(foto: "abc.jpg"));
        _fotos.AbrirAsync("abc.jpg", default).Returns(new FotoAbierta(new MemoryStream(), "image/jpeg"));

        var foto = await _servicio.FotoAsync(1, default);

        Assert.Equal("image/jpeg", foto.ContentType);
    }

    [Fact]
    public async Task Sin_foto_registrada_es_404()
    {
        _marcaciones.ObtenerAsync(1, default).Returns(FueraDeRango(foto: null));

        await Assert.ThrowsAsync<NoEncontradoException>(() => _servicio.FotoAsync(1, default));
    }

    [Fact]
    public async Task Si_el_archivo_ya_no_existe_es_404()
    {
        _marcaciones.ObtenerAsync(1, default).Returns(FueraDeRango(foto: "abc.jpg"));
        _fotos.AbrirAsync("abc.jpg", default).Returns((FotoAbierta?)null);

        await Assert.ThrowsAsync<NoEncontradoException>(() => _servicio.FotoAsync(1, default));
    }
}

using Mercaderismo.Application.Abstracciones;
using Mercaderismo.Application.Dtos;
using Mercaderismo.Application.Excepciones;
using Mercaderismo.Domain.Entidades;
using Mercaderismo.Domain.Enumeraciones;
using Mercaderismo.Domain.Servicios;

namespace Mercaderismo.Application.Servicios;

/// <summary>
/// «Asignación de rutas»: lo que hace el analista para decidir qué mercaderista visita qué local qué día.
/// Regla central: un local admite UNA sola visita planeada por día, sin importar el mercaderista.
/// Esa regla se comprueba aquí (para dar un mensaje claro) y además la garantiza la base de datos con una
/// restricción UNIQUE (por si dos analistas asignan lo mismo en el mismo instante).
/// </summary>
public class PlanAdminServicio(
    IPlanRepositorio planes,
    ILocalRepositorio locales,
    IUsuarioRepositorio usuarios,
    IMarcacionRepositorio marcaciones,
    IUnidadDeTrabajo unidadDeTrabajo,
    TimeProvider reloj)
{
    public const int TamanoDePagina = 50;

    /// <summary>Lista paginada. Si no se indica rango se muestran los últimos 7 días y los próximos 14 (igual que el sistema original).</summary>
    public Task<PaginaDto<PlanAdminDto>> ListarAsync(DateOnly? desde, DateOnly? hasta, int pagina, CancellationToken ct)
    {
        var hoy = HoraEcuador.Hoy(reloj);
        var d = desde ?? hoy.AddDays(-7);
        var h = hasta ?? hoy.AddDays(14);
        if (h < d) throw new ReglaDeNegocioException("La fecha fin no puede ser anterior a la fecha inicio");
        return planes.ListarAdminAsync(d, h, Math.Max(pagina, 1), TamanoDePagina, ct);
    }

    public async Task<IReadOnlyList<MercaderistaDto>> MercaderistasAsync(CancellationToken ct) =>
        (await usuarios.ListarMercaderistasActivosAsync(ct)).Select(u => new MercaderistaDto(u.Id, u.Username, u.Nombre)).ToList();

    public async Task<PlanAdminDto> CrearAsync(SolicitudPlan solicitud, string creadoPor, CancellationToken ct)
    {
        var mercaderista = await ObtenerMercaderistaAsync(solicitud.Mercaderista, ct);
        var local = await ObtenerLocalAsync(solicitud.LocalId, ct);

        var ocupados = await planes.DeLocalEnRangoAsync(local.Id, solicitud.FechaPlaneada, solicitud.FechaPlaneada, ct);
        if (ocupados.Count > 0)
            throw await ConflictoDeDiaAsync(solicitud.FechaPlaneada, ocupados[0].Mercaderista, ct);

        var plan = PlanSemanal.Crear(mercaderista.Username, local.Id, solicitud.FechaPlaneada, creadoPor);
        planes.Agregar(plan);
        await unidadDeTrabajo.GuardarCambiosAsync(ct);
        return ADto(plan, mercaderista, local, tieneMarcaciones: false);
    }

    /// <summary>
    /// Asigna el mismo local al mismo mercaderista cada día de un rango. Patrón «vista previa y confirmar»:
    /// con <c>Confirmar = false</c> solo se informa qué días se crearían y cuáles chocan, sin escribir nada.
    /// Con <c>true</c> se crean los días libres (todos en una sola transacción) y se omiten los que chocan.
    /// </summary>
    public async Task<ResultadoRango> CrearRangoAsync(SolicitudRango solicitud, string creadoPor, CancellationToken ct)
    {
        IReadOnlyList<DateOnly> dias;
        try { dias = RangoDeFechas.Dias(solicitud.FechaInicio, solicitud.FechaFin); }
        catch (ArgumentException e) { throw new ReglaDeNegocioException(e.Message); }

        var mercaderista = await ObtenerMercaderistaAsync(solicitud.Mercaderista, ct);
        var local = await ObtenerLocalAsync(solicitud.LocalId, ct);

        var ocupadoPorDia = (await planes.DeLocalEnRangoAsync(local.Id, solicitud.FechaInicio, solicitud.FechaFin, ct))
            .ToDictionary(p => p.FechaPlaneada);

        var libres = new List<DateOnly>();
        var conflictos = new List<ConflictoDeRango>();
        var nombres = new Dictionary<string, string>();    // para no consultar dos veces al mismo mercaderista
        foreach (var dia in dias)
        {
            if (!ocupadoPorDia.TryGetValue(dia, out var choque)) { libres.Add(dia); continue; }

            if (!nombres.TryGetValue(choque.Mercaderista, out var nombre))
                nombres[choque.Mercaderista] = nombre = await NombreDeAsync(choque.Mercaderista, ct);
            conflictos.Add(new ConflictoDeRango(dia.ToString("yyyy-MM-dd"), nombre));
        }

        var fechasACrear = libres.Select(d => d.ToString("yyyy-MM-dd")).ToList();
        if (!solicitud.Confirmar)
            return new ResultadoRango(fechasACrear, conflictos, Creados: 0);

        foreach (var dia in libres)
            planes.Agregar(PlanSemanal.Crear(mercaderista.Username, local.Id, dia, creadoPor));
        await unidadDeTrabajo.GuardarCambiosAsync(ct);      // todo o nada: si falla un día, no se crea ninguno
        return new ResultadoRango(fechasACrear, conflictos, libres.Count);
    }

    public async Task<PlanAdminDto> ActualizarAsync(long id, SolicitudPlanCambio cambio, CancellationToken ct)
    {
        var plan = await planes.ObtenerAsync(id, ct) ?? throw new NoEncontradoException("Plan no encontrado");

        // Editar un plan con marcación dejaría la marcación apuntando a un local/fecha que ya no corresponde.
        if (await marcaciones.ExistePorPlanAsync(id, ct))
            throw new ConflictoException("No se puede editar: esta ruta ya tiene una marcación registrada");

        var mercaderista = await ObtenerMercaderistaAsync(cambio.Mercaderista ?? plan.Mercaderista, ct);
        var local = await ObtenerLocalAsync(cambio.LocalId ?? plan.LocalId, ct);
        var fecha = cambio.FechaPlaneada ?? plan.FechaPlaneada;

        if (local.Id != plan.LocalId || fecha != plan.FechaPlaneada)
        {
            var choque = (await planes.DeLocalEnRangoAsync(local.Id, fecha, fecha, ct)).FirstOrDefault(p => p.Id != plan.Id);
            if (choque is not null) throw await ConflictoDeDiaAsync(fecha, choque.Mercaderista, ct);
        }

        plan.Mercaderista = mercaderista.Username;
        plan.LocalId = local.Id;
        plan.FechaPlaneada = fecha;
        await unidadDeTrabajo.GuardarCambiosAsync(ct);
        return ADto(plan, mercaderista, local, tieneMarcaciones: false);
    }

    public async Task EliminarAsync(long id, CancellationToken ct)
    {
        var plan = await planes.ObtenerAsync(id, ct) ?? throw new NoEncontradoException("Plan no encontrado");
        if (await marcaciones.ExistePorPlanAsync(id, ct))
            throw new ConflictoException("No se puede eliminar: esta ruta ya tiene una marcación registrada");

        planes.Eliminar(plan);
        await unidadDeTrabajo.GuardarCambiosAsync(ct);
    }

    // ---------- ayudas ----------

    /// <summary>El mercaderista tiene que existir, estar activo y ser realmente mercaderista (no se asigna una ruta a un analista).</summary>
    private async Task<Usuario> ObtenerMercaderistaAsync(string? username, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(username))
            throw new ReglaDeNegocioException("El mercaderista es obligatorio");

        var usuario = await usuarios.ObtenerPorUsernameAsync(username.Trim(), ct);
        if (usuario is null || !usuario.Activo || usuario.Rol != Rol.Mercaderista)
            throw new ReglaDeNegocioException("El mercaderista no existe o no está activo");
        return usuario;
    }

    private async Task<Local> ObtenerLocalAsync(long id, CancellationToken ct) =>
        await locales.ObtenerAsync(id, ct) ?? throw new NoEncontradoException("Local no encontrado");

    private async Task<string> NombreDeAsync(string username, CancellationToken ct) =>
        (await usuarios.ObtenerPorUsernameAsync(username, ct))?.Nombre ?? username;

    private async Task<ConflictoException> ConflictoDeDiaAsync(DateOnly fecha, string usernameDelChoque, CancellationToken ct) =>
        new($"Este punto ya fue asignado para el {fecha:yyyy-MM-dd} (mercaderista: {await NombreDeAsync(usernameDelChoque, ct)})");

    private static PlanAdminDto ADto(PlanSemanal p, Usuario mercaderista, Local local, bool tieneMarcaciones) => new(
        p.Id, mercaderista.Username, mercaderista.Nombre, local.Id, local.Codigo, local.Nombre,
        p.FechaPlaneada.ToString("yyyy-MM-dd"), Codigos.DeEstado(p.Estado), p.SalidaPendiente, tieneMarcaciones);
}

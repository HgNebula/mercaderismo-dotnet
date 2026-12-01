using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Mercaderismo.Application.Dtos;
using Mercaderismo.Application.Servicios;

namespace Mercaderismo.Api.Controllers;

/// <summary>Puntos de venta (locales). Solo ADMIN o ANALISTA.</summary>
[ApiController]
[Route("api/locales")]
[Authorize(Policy = "Panel")]
public class LocalesController(LocalServicio locales) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<LocalDto>> Listar(CancellationToken ct) => locales.ListarAsync(ct);

    /// <summary>Crea un local. 400 si faltan datos o las coordenadas no son válidas; 409 si el código ya existe.</summary>
    [HttpPost]
    [ProducesResponseType<LocalDto>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Crear([FromBody] SolicitudLocal solicitud, CancellationToken ct)
    {
        var local = await locales.CrearAsync(solicitud, ct);
        return Created($"/api/locales/{local.Id}", local);
    }
}

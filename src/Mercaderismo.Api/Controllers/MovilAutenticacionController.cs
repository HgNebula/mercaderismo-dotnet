using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Mercaderismo.Application.Dtos;
using Mercaderismo.Application.Servicios;

namespace Mercaderismo.Api.Controllers;

/// <summary>Inicio de sesión de la app móvil del mercaderista.</summary>
[ApiController]
[Route("api/mobile/auth")]
public class MovilAutenticacionController(AutenticacionServicio autenticacion) : ControllerBase
{
    /// <summary>Devuelve un token JWT. Solo para usuarios con rol MERCADERISTA.</summary>
    /// <remarks>Limitado a 10 intentos por minuto y por dirección IP, para frenar ataques de fuerza bruta.</remarks>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    [ProducesResponseType<LoginRespuesta>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public Task<LoginRespuesta> Login([FromBody] SolicitudLogin solicitud, CancellationToken ct) =>
        autenticacion.IniciarSesionMovilAsync(solicitud.Username, solicitud.Password, ct);
}

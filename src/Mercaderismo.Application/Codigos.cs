using Mercaderismo.Domain.Enumeraciones;

namespace Mercaderismo.Application;

/// <summary>
/// Traduce las enumeraciones del dominio a los textos que viajan por la API y se guardan en la base
/// (PENDIENTE, EN_CURSO, ...). Son los mismos valores del sistema original, para que la app móvil
/// existente pueda hablar con esta API sin cambios.
/// </summary>
public static class Codigos
{
    public static string DeEstado(EstadoVisita estado) => estado switch
    {
        EstadoVisita.Pendiente => "PENDIENTE",
        EstadoVisita.EnCurso => "EN_CURSO",
        EstadoVisita.Realizada => "REALIZADA",
        EstadoVisita.NoRealizada => "NO_REALIZADA",
        EstadoVisita.PorRevisar => "POR_REVISAR",
        _ => throw new ArgumentOutOfRangeException(nameof(estado), estado, null)
    };

    public static EstadoVisita AEstado(string codigo) => codigo switch
    {
        "PENDIENTE" => EstadoVisita.Pendiente,
        "EN_CURSO" => EstadoVisita.EnCurso,
        "REALIZADA" => EstadoVisita.Realizada,
        "NO_REALIZADA" => EstadoVisita.NoRealizada,
        "POR_REVISAR" => EstadoVisita.PorRevisar,
        _ => throw new ArgumentException($"Estado desconocido: {codigo}", nameof(codigo))
    };

    public static string DeTipo(TipoMarcacion tipo) => tipo switch
    {
        TipoMarcacion.Entrada => "ENTRADA",
        TipoMarcacion.Salida => "SALIDA",
        _ => throw new ArgumentOutOfRangeException(nameof(tipo), tipo, null)
    };

    public static bool TryATipo(string? codigo, out TipoMarcacion tipo)
    {
        switch (codigo?.Trim().ToUpperInvariant())
        {
            case "ENTRADA": tipo = TipoMarcacion.Entrada; return true;
            case "SALIDA": tipo = TipoMarcacion.Salida; return true;
            default: tipo = default; return false;
        }
    }

    public static string DeRol(Rol rol) => rol switch
    {
        Rol.Admin => "ADMIN",
        Rol.Analista => "ANALISTA",
        Rol.Mercaderista => "MERCADERISTA",
        _ => throw new ArgumentOutOfRangeException(nameof(rol), rol, null)
    };

    public static Rol ARol(string codigo) => codigo switch
    {
        "ADMIN" => Rol.Admin,
        "ANALISTA" => Rol.Analista,
        "MERCADERISTA" => Rol.Mercaderista,
        _ => throw new ArgumentException($"Rol desconocido: {codigo}", nameof(codigo))
    };
}

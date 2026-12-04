using AlmacenInteligente.Application.DTOs;
using AlmacenInteligente.Application.Interfaces;
using AlmacenInteligente.Domain.Constantes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AlmacenInteligente.API.Controllers;

// Proveedores y ruta del proveedor al almacén con Azure Maps (botón "Ver ruta"): solo admin.
// Los proveedores se cargan directo en la base; no hay alta desde la app.
[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/proveedores")]
public class ProveedoresController(IProveedorService servicio) : ApiControllerBase
{
    // GET api/proveedores
    [HttpGet]
    public async Task<ActionResult<List<ProveedorDto>>> Listar(CancellationToken ct)
    {
        var resultado = await servicio.ListarAsync(ct);
        return resultado.EsExito ? Ok(resultado.Valor) : ErrorHttp(resultado);
    }

    // GET api/proveedores/1/ruta — 200 con distancia, minutos e imagen del mapa en base64
    // 404 (no existe) / 409 (sin coordenadas) / 503 (Azure Maps no respondió o no está configurado)
    [HttpGet("{id:int}/ruta")]
    public async Task<ActionResult<RutaDto>> Ruta(int id, CancellationToken ct)
    {
        var resultado = await servicio.CalcularRutaAsync(id, ct);
        return resultado.EsExito ? Ok(resultado.Valor) : ErrorHttp(resultado);
    }
}

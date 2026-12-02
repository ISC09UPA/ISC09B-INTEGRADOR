using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProyectoInteligente.Application.DTOs;
using ProyectoInteligente.Application.Interfaces;
using ProyectoInteligente.Application.Mappings;

namespace ProyectoInteligente.API.Controllers;

[ApiController]
[Authorize(Roles = "admin")]
[Route("api/[controller]")]
public class PeopleCountController : ControllerBase
{
    private static readonly string[] AllowedTypes = { "image/jpeg", "image/png", "image/bmp" };
    private const long MaxBytes = 20 * 1024 * 1024;

    private readonly IPeopleCounterService _visionService;
    private readonly IAzureOpenAIService _openAiService;
    private readonly IIntegracionService _integracionService;

    public PeopleCountController(
        IPeopleCounterService visionService,
        IAzureOpenAIService openAiService,
        IIntegracionService integracionService)
    {
        _visionService = visionService;
        _openAiService = openAiService;
        _integracionService = integracionService;
    }

    [HttpPost]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<PeopleCountDto>> Count(IFormFile image, CancellationToken cancellationToken)
    {
        if (image == null || image.Length == 0)
            return BadRequest("Debes enviar una imagen.");

        if (image.Length > MaxBytes)
            return BadRequest("La imagen supera los 20 MB.");

        if (!AllowedTypes.Contains(image.ContentType))
            return BadRequest("Formato no soportado. Usa JPG, PNG o BMP.");

        // Mexico has no DST now, and the container clock is UTC
        string horaRegistro = DateTime.UtcNow.AddHours(-6).ToString("HH:mm:ss");

        // 1. Azure Vision analysis
        await using var stream = image.OpenReadStream();
        var peopleCount = await _visionService.CountAsync(stream, cancellationToken);

        // 2. Azure OpenAI (gpt-4.1) summarizes the raw context into the JSON summary
        var resumenIa = await _openAiService.GenerarResumenAsync(
            peopleCount.ContextoCrudo,
            peopleCount.TotalPeople,
            horaRegistro
        );
        peopleCount.ResumenIa = resumenIa;

        // 3. Save to SQL Server (store the count Vision measured, not what the model wrote)
        resumenIa.Personas = peopleCount.TotalPeople;
        await _integracionService.GuardarEnDbSqlAsync(resumenIa, cancellationToken);

        // 4. Hand off to the mobile app
        _integracionService.EnviarAAppMovil(resumenIa);

        // 5. Return the DTO with count, time and summary
        return Ok(peopleCount.ToDto());
    }
}

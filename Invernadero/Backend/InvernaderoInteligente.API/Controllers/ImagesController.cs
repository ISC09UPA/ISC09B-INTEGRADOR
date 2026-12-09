using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/images")]
public class ImagesController : ControllerBase
{
    private const long MaxImageSizeBytes = 5 * 1024 * 1024;
    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/png", "image/webp"
    };

    private readonly IImageClassificationService _service;
    private readonly IBlobStorageService _blobs;
    private readonly IClasificacionImagenRepository _clasificaciones;

    public ImagesController(
        IImageClassificationService service,
        IBlobStorageService blobs,
        IClasificacionImagenRepository clasificaciones)
    {
        _service = service;
        _blobs = blobs;
        _clasificaciones = clasificaciones;
    }

    [Authorize(Roles = "Administrador")]
    [HttpPost("upload")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxImageSizeBytes + 64 * 1024)]
    public async Task<IActionResult> Upload(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0) return BadRequest("Selecciona una imagen.");
        if (file.Length > MaxImageSizeBytes) return BadRequest("La imagen no puede superar 5 MB.");
        if (!AllowedContentTypes.Contains(file.ContentType))
            return BadRequest("Formato no permitido. Usa JPG, PNG o WEBP.");

        try
        {
            await using var stream = file.OpenReadStream();
            var blobName = await _blobs.UploadPhotoAsync(stream, file.FileName, file.ContentType, ct);
            return Ok(new
            {
                blobName,
                url = Url.Action(nameof(GetImage), new { blobName }),
                message = "Imagen guardada. Usa blobName en POST /api/images/classify."
            });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [Authorize(Roles = "Administrador")]
    [HttpPost("classify")]
    public async Task<ActionResult<ImageClassificationResultDto>> Classify(
        [FromBody] ClassifyRequestDto request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.BlobName)) return BadRequest("BlobName es obligatorio.");
        try { return Ok(await _service.ClassifyBlobAsync(request.BlobName, ct)); }
        catch (FileNotFoundException ex) { return NotFound(ex.Message); }
    }

    [HttpGet("latest")]
    public async Task<ActionResult<ImageClassificationResultDto?>> Latest(CancellationToken ct)
    {
        var ultimas = await _clasificaciones.ObtenerUltimasAsync(1, ct);
        return Ok(ultimas.FirstOrDefault());
    }

    [HttpGet("classifications")]
    public async Task<IActionResult> Classifications([FromQuery] int cantidad = 20, CancellationToken ct = default)
    {
        var lista = await _clasificaciones.ObtenerListaAsync(cantidad, ct);
        return Ok(lista);
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var fotos = await _blobs.ListAsync(ct);
        var ordenadas = fotos.OrderByDescending(f => f.LastModified).ToList();

        var items = ordenadas.Select(f => new
        {
            id = f.Name,
            etiqueta = FormatearFecha(f.LastModified),
            blobName = f.Name,
            url = Url.Action(nameof(GetImage), new { blobName = f.Name }),
            color = "#5E9B47"
        }).ToList();

        var fotoPlanta = items.FirstOrDefault();

        return Ok(new { fotos = items, fotoPlanta });
    }

    [Authorize(Roles = "Administrador")]
    [HttpDelete("{blobName}")]
    public async Task<IActionResult> Delete(string blobName, CancellationToken ct)
    {
        await _blobs.DeleteAsync(blobName, ct);
        return Ok(new { ok = true });
    }

    [AllowAnonymous]
    [HttpGet("{blobName}")]
    public async Task<IActionResult> GetImage(string blobName, CancellationToken ct)
    {
        if (!await _blobs.ExistsAsync(blobName, ct))
            return NotFound();

        var stream = await _blobs.OpenReadAsync(blobName, ct);
        return File(stream, ObtenerContentType(blobName));
    }

    private static string ObtenerContentType(string blobName) =>
        Path.GetExtension(blobName).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "application/octet-stream"
        };

    private static string FormatearFecha(DateTimeOffset fecha)
    {
        var local = fecha.LocalDateTime;
        if (local.Date == DateTime.Today)
            return $"Hoy, {local:HH:mm}";
        return local.ToString("dd MMM");
    }
}

using AlimentadorInteligente.Application;
using AlimentadorInteligente.Application.Abstractions;
using AlimentadorInteligente.Application.DTOs;
using AlimentadorInteligente.Application.Services;
using AlimentadorInteligente.Domain.Entities;
using AlimentadorInteligente.Infrastructure.Options;
using AlimentadorInteligente.Infrastructure.Persistence;
using AlimentadorInteligente.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AlimentadorInteligente.Tests;

internal sealed class NotificadorFalso : INotificadorTiempoReal
{
    /// <summary>Comandos enviados por ComandoActualizado, con el alimentador al que se mandaron.</summary>
    public List<(int AlimentadorId, ComandoDto Comando)> Comandos { get; } = [];

    public Task VisitaRegistradaAsync(int alimentadorId, VisitaDto visita, CancellationToken ct = default) => Task.CompletedTask;
    public Task AlertaCreadaAsync(int alimentadorId, AlertaDto alerta, CancellationToken ct = default) => Task.CompletedTask;
    public Task ComandoActualizadoAsync(int alimentadorId, ComandoDto comando, CancellationToken ct = default)
    {
        Comandos.Add((alimentadorId, comando));
        return Task.CompletedTask;
    }
    public Task EstadoAlimentadorAsync(int alimentadorId, EstadoAlimentadorDto estado, CancellationToken ct = default) => Task.CompletedTask;
}

internal sealed class PushFalso : IPushService
{
    /// <summary>Push que se habrían enviado, con sus tokens.</summary>
    public List<(IReadOnlyList<string> Tokens, string Titulo, string Cuerpo)> Envios { get; } = [];

    public Task EnviarAsync(IEnumerable<string> expoTokens, string titulo, string cuerpo, CancellationToken ct = default)
    {
        Envios.Add((expoTokens.ToList(), titulo, cuerpo));
        return Task.CompletedTask;
    }
}

/// <summary>Cola de alertas que solo apunta los ids publicados.</summary>
internal sealed class ColaFalsa : IColaAlertas
{
    public List<int> Publicadas { get; } = [];

    public Task PublicarAsync(int alertaId, CancellationToken ct = default)
    {
        Publicadas.Add(alertaId);
        return Task.CompletedTask;
    }
}

internal sealed class EmailFalso : IEmailService
{
    /// <summary>Correos que se habrían enviado, en orden.</summary>
    public List<(string Destinatario, string Asunto, string Html, string TextoPlano)> Envios { get; } = [];

    public Task EnviarAsync(string destinatario, string asunto, string html, string textoPlano, CancellationToken ct = default)
    {
        Envios.Add((destinatario, asunto, html, textoPlano));
        return Task.CompletedTask;
    }
}

internal sealed class ArchivosFalsos : IAlmacenamientoArchivos
{
    /// <summary>Blobs subidos, por "contenedor/nombre".</summary>
    public Dictionary<string, byte[]> Blobs { get; } = [];

    public Uri GenerarUrlSubida(string contenedor, string blobNombre, TimeSpan vigencia) => new("https://prueba.local/subida");
    public Uri GenerarUrlDescarga(string contenedor, string blobNombre, TimeSpan vigencia) => new("https://prueba.local/descarga");

    public async Task SubirAsync(string contenedor, string blobNombre, Stream contenido, CancellationToken ct = default)
    {
        using var copia = new MemoryStream();
        await contenido.CopyToAsync(copia, ct);
        Blobs[$"{contenedor}/{blobNombre}"] = copia.ToArray();
    }

    public Task EliminarAsync(string contenedor, string blobNombre, CancellationToken ct = default)
    {
        Blobs.Remove($"{contenedor}/{blobNombre}");
        return Task.CompletedTask;
    }
}

internal sealed class UsuarioFalso(int id) : IUsuarioActual
{
    public int Id => id;
}

/// <summary>Identificador que no llama a Azure y devuelve siempre la misma mascota.</summary>
internal sealed class IdentificadorFalso : IIdentificadorMascotas
{
    /// <summary>Última imagen recibida, para comprobar que el servicio le pasa los bytes de la foto.</summary>
    public byte[]? Imagen { get; private set; }
    public string? TipoContenido { get; private set; }

    public Task<IdentificacionDto> IdentificarAsync(byte[] imagen, string tipoContenido, CancellationToken ct = default)
    {
        Imagen = imagen;
        TipoContenido = tipoContenido;
        return Task.FromResult(new IdentificacionDto(
            true, "Perro", "Labrador Retriever", 0.82, "Grande", "Croquetas, 2 tazas al día", "Casa con jardín",
            "Tranquilo", ["Cepillar el pelo", "Paseos diarios"], null));
    }
}

/// <summary>Base en memoria con un dueño, una Pi conectada y un alimentador.</summary>
internal sealed class Escenario : IDisposable
{
    public const int DuenoId = 1;
    public const string Feeder = "feeder01";

    public AppDbContext Db { get; }
    public ArchivosFalsos Archivos { get; } = new();
    public NotificadorFalso Notificador { get; } = new();
    public PushFalso Push { get; } = new();
    public EmailFalso Email { get; } = new();
    public ColaFalsa Cola { get; } = new();
    public IdentificadorFalso Identificador { get; } = new();
    public Gateway Gateway { get; }
    public Alimentador Alimentador { get; }

    public Escenario()
    {
        Db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

        Gateway = new Gateway { DeviceId = "pi-casa", DeviceKeyHash = "x", UltimoHeartbeat = DateTimeOffset.UtcNow };
        Alimentador = new Alimentador { Codigo = Feeder, Nombre = "Cocina", Gateway = Gateway };
        Alimentador.Miembros.Add(new MiembroAlimentador
        {
            UsuarioId = DuenoId,
            Usuario = new Usuario { Id = DuenoId, Nombre = "Diego", Email = "diego@example.com", PasswordHash = "x" },
            Rol = Domain.Enums.RolAlimentador.Dueno
        });
        Db.Alimentadores.Add(Alimentador);
        Db.SaveChanges();
    }

    public Mascota AgregarMascota(Domain.Enums.Especie especie, string nombre = "Michi", string? rfid = null)
    {
        var mascota = new Mascota
        {
            AlimentadorId = Alimentador.Id,
            Nombre = nombre,
            Especie = especie,
            PesoKg = 4,
            EtiquetaRfid = rfid,
            CreadoEn = DateTimeOffset.UtcNow.AddDays(-2)
        };
        Db.Mascotas.Add(mascota);
        Db.SaveChanges();
        return mascota;
    }

    public AlertaService Alertas() => new(Db, null!, new NotificadorFalso(), Cola);

    /// <summary>El consumidor de la cola: en producción lo llama ProcesadorAlertasJob.</summary>
    public DespachadorAlertas Despachador() => new(Db, Push, Email, new NotificacionEmailOpciones(), TimeProvider.System);

    public DispositivoService Dispositivo() => new(
        Db, Alertas(), new NotificadorFalso(), Archivos, NullLogger<DispositivoService>.Instance);

    public MonitoreoService Monitoreo() => new(Db, Alertas(), new NotificadorFalso(), TimeProvider.System);

    public MascotaService Mascotas()
        => new(Db, new AccesoAlimentador(Db, new UsuarioFalso(DuenoId)));

    /// <summary>Identificación de mascotas por foto, con el identificador falso.</summary>
    public IdentificacionService Identificaciones(int usuarioId = DuenoId)
        => new(Identificador, Archivos, new UsuarioFalso(usuarioId));

    /// <summary>Servicio OTA usado por el dueño; con <paramref name="esAdministrador"/> se le da o quita el rol.</summary>
    public OtaService Ota(bool esAdministrador = true)
    {
        Db.Usuarios.Find(DuenoId)!.EsAdministrador = esAdministrador;
        Db.SaveChanges();
        return new(Db, new UsuarioFalso(DuenoId), Archivos);
    }

    public AlimentadorService Alimentadores(int usuarioId = DuenoId)
        => new(Db, new UsuarioFalso(usuarioId), new AccesoAlimentador(Db, new UsuarioFalso(usuarioId)));

    public Usuario AgregarUsuario(int id, Domain.Enums.RolAlimentador? rol = null)
    {
        var usuario = new Usuario { Id = id, Nombre = $"Usuario {id}", Email = $"usuario{id}@example.com", PasswordHash = "x" };
        Db.Usuarios.Add(usuario);
        if (rol is not null)
            Db.MiembrosAlimentador.Add(new MiembroAlimentador { AlimentadorId = Alimentador.Id, UsuarioId = id, Rol = rol.Value });
        Db.SaveChanges();
        return usuario;
    }

    // --- Autenticación y administración ---

    public AuthService Auth(params string[] correosIniciales)
    {
        var jwt = Microsoft.Extensions.Options.Options.Create(new JwtOptions { Key = new string('k', 32) });
        return new(Db, new TokenService(jwt), new PasswordHasher(), new UsuarioFalso(DuenoId),
            new AdminOpciones { CorreosIniciales = correosIniciales });
    }

    /// <summary>Da el rol de administrador al usuario (por omisión, al dueño del escenario).</summary>
    public Usuario HacerAdministrador(int usuarioId = DuenoId)
    {
        var usuario = Db.Usuarios.Find(usuarioId)!;
        usuario.EsAdministrador = true;
        Db.SaveChanges();
        return usuario;
    }

    public AdminUsuarioService AdminUsuarios(int usuarioId = DuenoId) => new(Db, new UsuarioFalso(usuarioId));

    public AdminAlimentadorService AdminAlimentadores() => new(Db);

    public AdminEmbebidosService AdminEmbebidos()
    {
        var jwt = Microsoft.Extensions.Options.Options.Create(new JwtOptions { Key = new string('k', 32) });
        return new(Db, new TokenService(jwt), Archivos);
    }

    public AdminOtaService AdminOta(int usuarioId = DuenoId) => new(Db, new UsuarioFalso(usuarioId), Notificador);

    public AdminResumenService AdminResumen() => new(Db);

    public void Dispose() => Db.Dispose();
}

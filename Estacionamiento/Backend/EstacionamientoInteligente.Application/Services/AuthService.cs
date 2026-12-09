using EstacionamientoInteligente.Application.Interfaces;
using EstacionamientoInteligente.Application.Interfaces.Externos;
using EstacionamientoInteligente.Domain.Comun;
using EstacionamientoInteligente.Domain.DAOs;
using EstacionamientoInteligente.Domain.DTOs;
using EstacionamientoInteligente.Domain.Enums;
using EstacionamientoInteligente.Domain.Models;

namespace EstacionamientoInteligente.Application.Services;

/// <summary>Login, registro y "mi perfil" (CU-01 a CU-03).</summary>
public class AuthService(
    IUsuarioDao usuarios,
    IUnidadDeTrabajo unidadDeTrabajo,
    IHasherContrasenas hasher,
    IGeneradorToken generadorToken,
    IEnviadorCorreos correos,
    IAlmacenCodigosRecuperacion codigos,
    TimeProvider reloj) : IAuthService
{
    /// <summary>
    /// Mismo mensaje para correo inexistente, contraseña mala o rol equivocado,
    /// para no darle pistas a quien intenta adivinar cuentas.
    /// </summary>
    private const string MensajeCredencialesInvalidas = "Correo, contraseña o rol incorrectos.";

    private const string MensajeCodigoInvalido = "El código no es válido o ya venció. Pide uno nuevo.";
    public const int MinutosCodigo = 15;
    private const int IntentosMaximos = 5;
    private static readonly TimeSpan EsperaEntreCodigos = TimeSpan.FromSeconds(60);

    public async Task<TokenResponse> IniciarSesionAsync(LoginRequest request)
    {
        var correo = Usuario.NormalizarCorreo(request.Correo);
        var usuario = await usuarios.ObtenerPorCorreoAsync(correo);

        if (usuario is null
            || !hasher.Verificar(request.Contrasena, usuario.ContrasenaHash)
            || usuario.Rol != request.Rol)
        {
            throw new ExcepcionNoAutenticado(MensajeCredencialesInvalidas);
        }

        correos.Encolar(PlantillasCorreo.InicioSesion(usuario.Nombre, usuario.Correo, usuario.Rol, reloj.GetUtcNow().UtcDateTime));

        // Se vuelve a leer con sus vehículos para devolver las placas en la respuesta.
        var completo = await usuarios.ObtenerPorIdAsync(usuario.Id) ?? usuario;
        return CrearRespuesta(completo);
    }

    public async Task<TokenResponse> RegistrarAsync(RegistroRequest request)
    {
        var correo = Usuario.NormalizarCorreo(request.Correo);

        if (await usuarios.ExisteCorreoAsync(correo))
            throw new ExcepcionConflicto("Ya existe una cuenta con ese correo.");

        var usuario = Usuario.Crear(
            request.Nombre,
            correo,
            hasher.Hashear(request.Contrasena),
            RolUsuario.Usuario,          // El registro público nunca crea administradores.
            reloj.GetUtcNow().UtcDateTime);

        usuarios.Agregar(usuario);
        await unidadDeTrabajo.GuardarCambiosAsync();

        correos.Encolar(PlantillasCorreo.Bienvenida(usuario.Nombre, usuario.Correo));

        return CrearRespuesta(usuario);
    }

    public async Task SolicitarRecuperacionAsync(SolicitarRecuperacionRequest request)
    {
        var correo = Usuario.NormalizarCorreo(request.Correo);
        var usuario = await usuarios.ObtenerPorCorreoAsync(correo);
        if (usuario is null)
            return; // Sin cuenta: se responde igual, sin mandar nada.

        var ahora = reloj.GetUtcNow().UtcDateTime;

        // Si acaba de pedir uno, no se manda otro (evita llenarle la bandeja a alguien).
        if (codigos.Obtener(correo) is { } previo && ahora - previo.Creado < EsperaEntreCodigos)
            return;

        var codigo = System.Security.Cryptography.RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        codigos.Guardar(correo, new CodigoRecuperacion(hasher.Hashear(codigo), ahora, ahora.AddMinutes(MinutosCodigo), 0));

        correos.Encolar(PlantillasCorreo.CodigoRecuperacion(usuario.Nombre, usuario.Correo, codigo, MinutosCodigo));
    }

    public async Task RestablecerContrasenaAsync(RestablecerContrasenaRequest request)
    {
        var correo = Usuario.NormalizarCorreo(request.Correo);
        var ahora = reloj.GetUtcNow().UtcDateTime;

        var guardado = codigos.Obtener(correo);
        if (guardado is null || guardado.Expira < ahora || guardado.Intentos >= IntentosMaximos)
        {
            if (guardado is not null)
                codigos.Quitar(correo);
            throw new ExcepcionDominio(MensajeCodigoInvalido);
        }

        if (!hasher.Verificar(request.Codigo.Trim(), guardado.Hash))
        {
            codigos.Guardar(correo, guardado with { Intentos = guardado.Intentos + 1 });
            throw new ExcepcionDominio(MensajeCodigoInvalido);
        }

        var usuario = await usuarios.ObtenerPorCorreoAsync(correo)
            ?? throw new ExcepcionDominio(MensajeCodigoInvalido);

        usuario.CambiarContrasena(hasher.Hashear(request.NuevaContrasena));
        await unidadDeTrabajo.GuardarCambiosAsync();
        codigos.Quitar(correo); // un código sirve una sola vez

        correos.Encolar(PlantillasCorreo.ContrasenaCambiada(usuario.Nombre, usuario.Correo, ahora));
    }

    public async Task<UsuarioDto> ObtenerPerfilAsync(Guid usuarioId)
    {
        var usuario = await usuarios.ObtenerPorIdAsync(usuarioId)
            ?? throw new ExcepcionNoEncontrado("El usuario no existe.");

        return AUsuarioDto(usuario);
    }

    private TokenResponse CrearRespuesta(Usuario usuario)
    {
        var token = generadorToken.Generar(usuario);
        return new TokenResponse(token.Token, token.Expira, AUsuarioDto(usuario));
    }

    /// <summary>Solo las placas legibles de vehículos dados de alta.</summary>
    private static UsuarioDto AUsuarioDto(Usuario usuario) =>
        new(
            usuario.Id,
            usuario.Nombre,
            usuario.Correo,
            usuario.Rol,
            usuario.Vehiculos
                .Where(v => v.Estado == EstadoVehiculo.Alta && v.Placa is not null)
                .Select(v => v.Placa!.Valor)
                .ToList());
}

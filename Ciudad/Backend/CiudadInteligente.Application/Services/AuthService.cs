using System.Net.Mail;
using CiudadInteligente.Application.DTOs;
using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Application.Mappings;
using CiudadInteligente.Application.Seguridad;
using CiudadInteligente.Domain;
using CiudadInteligente.Domain.Entities;
using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Application.Services;

public class AuthService : IAuthService
{
    private const string MensajeCredenciales = "Correo, contraseña o rol incorrectos";

    private readonly IUsuarioRepository _usuarios;
    private readonly IUnidadDeTrabajo _uow;
    private readonly IGeneradorToken _tokens;

    public AuthService(IUsuarioRepository usuarios, IUnidadDeTrabajo uow, IGeneradorToken tokens)
    {
        _usuarios = usuarios;
        _uow = uow;
        _tokens = tokens;
    }

    public async Task<ResultadoAuth> LoginAsync(LoginRequestDto request)
    {
        var correo = (request.Correo ?? string.Empty).Trim();
        if (correo.Length == 0 || string.IsNullOrEmpty(request.Password))
            return ResultadoAuth.Falla(MensajeCredenciales);

        var usuario = await _usuarios.ObtenerPorCorreoAsync(correo);

        // Se verifica la contraseña aunque el usuario no exista (mismo tiempo de respuesta:
        // no se revela qué correos están registrados)
        var hash = usuario?.PasswordHash ?? "PBKDF2$100000$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";
        var valida = ContrasenaHasher.Verificar(request.Password, hash);
        if (usuario is null || !valida) return ResultadoAuth.Falla(MensajeCredenciales);

        // el rol elegido en la app debe coincidir con el del usuario
        if (!string.IsNullOrWhiteSpace(request.Rol))
        {
            if (!CodigosDb.TryDeCodigo<RolUsuario>(request.Rol, out var rol) || usuario.Rol != rol)
                return ResultadoAuth.Falla(MensajeCredenciales);
        }

        // Actualiza hashes del formato anterior a PBKDF2
        if (ContrasenaHasher.NecesitaActualizar(usuario.PasswordHash))
        {
            usuario.PasswordHash = ContrasenaHasher.Hash(request.Password);
            await _uow.GuardarCambiosAsync();
        }

        return ResultadoAuth.Ok(CrearSesion(usuario));
    }

    public async Task<ResultadoAuth> RegistrarAsync(RegistroDto dto)
    {
        var nombre = (dto.Nombre ?? string.Empty).Trim();
        var correo = (dto.Correo ?? string.Empty).Trim().ToLowerInvariant();

        if (nombre.Length < 3 || nombre.Length > 100)
            return ResultadoAuth.Falla("Escribe tu nombre (3 a 100 caracteres)");
        if (!EsCorreoValido(correo))
            return ResultadoAuth.Falla("El correo no es válido");

        var errorPassword = ContrasenaHasher.ValidarFortaleza(dto.Password);
        if (errorPassword != null) return ResultadoAuth.Falla(errorPassword);

        if (await _usuarios.ExisteCorreoAsync(correo))
            return ResultadoAuth.Falla("Ya existe una cuenta con ese correo");

        var usuario = new Usuario
        {
            Nombre = nombre,
            Correo = correo,
            PasswordHash = ContrasenaHasher.Hash(dto.Password),
            Rol = RolUsuario.Ciudadano,      // el registro público nunca crea administradores
            Detalle = correo,
            CreadoEn = DateTime.UtcNow
        };
        _usuarios.Agregar(usuario);
        await _uow.GuardarCambiosAsync();

        return ResultadoAuth.Ok(CrearSesion(usuario));
    }

    public async Task<UsuarioDto?> ObtenerPerfilAsync(int usuarioId)
    {
        var usuario = await _usuarios.ObtenerPorIdAsync(usuarioId);
        return usuario?.ToDto();
    }

    private SesionDto CrearSesion(Usuario usuario)
    {
        var (token, expira) = _tokens.Generar(usuario);
        return new SesionDto { Token = token, ExpiraEn = expira, Usuario = usuario.ToDto() };
    }

    private static bool EsCorreoValido(string correo)
    {
        if (correo.Length < 5 || correo.Length > 150) return false;
        try
        {
            var direccion = new MailAddress(correo);
            return direccion.Address == correo && correo.Contains('.');
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

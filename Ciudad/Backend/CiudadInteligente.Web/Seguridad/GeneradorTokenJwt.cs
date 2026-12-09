using CiudadInteligente.Application.Interfaces;
using CiudadInteligente.Domain;
using CiudadInteligente.Domain.Entities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CiudadInteligente.Web.Seguridad;

public class GeneradorTokenJwt : IGeneradorToken
{
    private readonly OpcionesJwt _opciones;
    public GeneradorTokenJwt(OpcionesJwt opciones) => _opciones = opciones;

    public (string Token, DateTime ExpiraEn) Generar(Usuario usuario)
    {
        var ahora = DateTime.UtcNow;
        var expira = ahora.AddHours(_opciones.HorasValidez);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _opciones.Emisor,
            Audience = _opciones.Audiencia,
            IssuedAt = ahora,
            NotBefore = ahora,
            Expires = expira,
            Claims = new Dictionary<string, object>
            {
                [Claims.UsuarioId] = usuario.Id.ToString(),
                [Claims.Rol] = CodigosDb.ACodigo(usuario.Rol),
                [Claims.Nombre] = usuario.Nombre,
                [Claims.Correo] = usuario.Correo,
                ["jti"] = Guid.NewGuid().ToString("N")
            },
            SigningCredentials = new SigningCredentials(_opciones.LlaveFirma, SecurityAlgorithms.HmacSha256)
        };

        return (new JsonWebTokenHandler().CreateToken(descriptor), expira);
    }
}

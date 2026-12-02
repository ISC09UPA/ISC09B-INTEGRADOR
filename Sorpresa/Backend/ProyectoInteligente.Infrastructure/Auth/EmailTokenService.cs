using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using ProyectoInteligente.Application.Common.Interfaces;

namespace ProyectoInteligente.Infrastructure.Auth;

public class EmailTokenService(IConfiguration config) : IEmailTokenService
{
    private static readonly TimeSpan Vigencia = TimeSpan.FromHours(24);

    public string Create(int userId)
    {
        var payload = $"confirm.{userId}.{DateTimeOffset.UtcNow.Add(Vigencia).ToUnixTimeSeconds()}";
        return $"{Codificar(Encoding.UTF8.GetBytes(payload))}.{Codificar(Firmar(payload))}";
    }

    public bool TryValidate(string? token, out int userId)
    {
        userId = 0;
        var partes = token?.Split('.');
        if (partes is not { Length: 2 }) return false;
        try
        {
            var payload = Encoding.UTF8.GetString(Decodificar(partes[0]));
            if (!CryptographicOperations.FixedTimeEquals(Firmar(payload), Decodificar(partes[1]))) return false;

            var campos = payload.Split('.');
            if (campos.Length != 3 || campos[0] != "confirm") return false;
            if (long.Parse(campos[2]) < DateTimeOffset.UtcNow.ToUnixTimeSeconds()) return false;

            userId = int.Parse(campos[1]);
            return true;
        }
        catch (Exception e) when (e is FormatException or OverflowException)
        {
            return false;
        }
    }

    private byte[] Firmar(string payload) =>
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(config["Jwt:Key"]!), Encoding.UTF8.GetBytes(payload));

    private static string Codificar(byte[] datos) =>
        Convert.ToBase64String(datos).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Decodificar(string texto)
    {
        texto = texto.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(texto.PadRight(texto.Length + (4 - texto.Length % 4) % 4, '='));
    }
}

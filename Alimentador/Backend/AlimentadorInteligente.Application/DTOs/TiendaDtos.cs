namespace AlimentadorInteligente.Application.DTOs;

/// <summary>Giro de la tienda, según las categorías de Azure Maps que se consultan.</summary>
public enum CategoriaTienda { Super, Mini, Abarrotes }

/// <summary>Tienda cercana donde comprar alimento (supermercado, minisúper o abarrotes).</summary>
public record TiendaDto(
    string Id, string Nombre, CategoriaTienda Categoria, double Lat, double Lon,
    string? Direccion, string? Telefono, int DistanciaMetros);

/// <summary>
/// Credencial para el Azure Maps Web SDK v3 dentro del WebView de la app: "aad" trae el token de Entra ID
/// de la identidad administrada y "clave" solo existe en desarrollo (suscripción por llave).
/// </summary>
public record CredencialMapaDto(string Tipo, string Valor, string? ClientId, DateTimeOffset? ExpiraEn);

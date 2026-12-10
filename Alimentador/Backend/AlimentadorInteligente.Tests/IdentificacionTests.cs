using AlimentadorInteligente.Application;
using FluentValidation;

namespace AlimentadorInteligente.Tests;

public class IdentificacionTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0x01, 0x02, 0x03];

    [Fact]
    public async Task Guarda_la_foto_y_devuelve_la_identificacion()
    {
        using var e = new Escenario();

        var identificacion = await e.Identificaciones()
            .IdentificarAsync(new MemoryStream(Jpeg), "image/jpeg", Jpeg.Length);

        Assert.True(identificacion.EsMascota);
        Assert.Equal("Perro", identificacion.Especie);
        Assert.Equal("Labrador Retriever", identificacion.Raza);
        Assert.Equal(2, identificacion.Cuidados.Count);
        // La URL se firma para el blob que acaba de subirse
        Assert.Equal("https://prueba.local/descarga", identificacion.FotoUrl);

        var blob = Assert.Single(e.Archivos.Blobs);
        Assert.Equal($"identificaciones/{Escenario.DuenoId}", blob.Key[..blob.Key.LastIndexOf('/')]);
        Assert.EndsWith(".jpg", blob.Key);
        Assert.Equal(Jpeg, blob.Value);
        Assert.Equal(Jpeg, e.Identificador.Imagen);
        Assert.Equal("image/jpeg", e.Identificador.TipoContenido);
    }

    [Fact]
    public async Task Una_foto_png_se_guarda_con_extension_png()
    {
        using var e = new Escenario();

        await e.Identificaciones().IdentificarAsync(new MemoryStream(Jpeg), "image/png", Jpeg.Length);

        Assert.EndsWith(".png", Assert.Single(e.Archivos.Blobs).Key);
    }

    [Fact]
    public async Task Una_foto_que_no_es_jpeg_ni_png_no_se_procesa()
    {
        using var e = new Escenario();

        await Assert.ThrowsAsync<ValidationException>(
            () => e.Identificaciones().IdentificarAsync(new MemoryStream(Jpeg), "image/gif", Jpeg.Length));

        Assert.Empty(e.Archivos.Blobs);
        Assert.Null(e.Identificador.Imagen);
    }

    [Fact]
    public async Task Una_foto_de_mas_de_5_MB_no_se_procesa()
    {
        using var e = new Escenario();

        await Assert.ThrowsAsync<ValidationException>(() => e.Identificaciones().IdentificarAsync(
            new MemoryStream(Jpeg), "image/jpeg", Constantes.MaxTamanoFotoIdentificacion + 1));

        Assert.Empty(e.Archivos.Blobs);
        Assert.Null(e.Identificador.Imagen);
    }
}

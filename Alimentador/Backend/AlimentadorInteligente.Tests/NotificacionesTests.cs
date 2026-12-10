using AlimentadorInteligente.Application.DTOs;
using AlimentadorInteligente.Domain.Enums;
using AlimentadorInteligente.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace AlimentadorInteligente.Tests;

public class NotificacionesTests
{
    [Fact]
    public async Task Una_alerta_importante_llega_solo_a_quien_quiere_correo()
    {
        using var e = new Escenario();
        e.AgregarUsuario(2, RolAlimentador.Cuidador);
        var inactivo = e.AgregarUsuario(3, RolAlimentador.Cuidador);
        inactivo.Activo = false;
        var sinCorreo = e.AgregarUsuario(4, RolAlimentador.Cuidador);
        sinCorreo.RecibirAlertasEmail = false;
        await e.Db.SaveChangesAsync();

        await e.Alertas().CrearAsync(
            e.Alimentador.Id, null, TipoAlerta.NoHaComido, "Luna no ha comido.", DateTimeOffset.UtcNow);
        await e.Despachador().DespacharAsync(e.Cola.Publicadas.Single());

        // Un correo por destinatario: el dueño y el cuidador activo que no lo apagó
        Assert.Equal(
            new[] { "diego@example.com", "usuario2@example.com" },
            e.Email.Envios.Select(envio => envio.Destinatario).OrderBy(d => d));

        var primero = e.Email.Envios[0];
        Assert.Equal("Spencer · Tu mascota no ha comido", primero.Asunto);
        Assert.Contains("Hola Diego:", primero.Html);
        Assert.Contains("Luna no ha comido.", primero.Html);
        Assert.Contains("Cocina", primero.Html);
        Assert.Contains("Hola Diego:", primero.TextoPlano);
    }

    [Fact]
    public async Task Una_alerta_de_conexion_restablecida_no_manda_correo()
    {
        using var e = new Escenario();

        await e.Alertas().CrearAsync(
            e.Alimentador.Id, null, TipoAlerta.ConexionRestablecida, "La conexión se restableció.", DateTimeOffset.UtcNow);
        await e.Despachador().DespacharAsync(e.Cola.Publicadas.Single());

        Assert.Empty(e.Email.Envios);
        Assert.Equal(1, await e.Db.Alertas.CountAsync());
    }

    [Fact]
    public async Task El_correo_de_una_alerta_atrasada_dice_la_hora_local()
    {
        using var e = new Escenario();
        var ocurrida = DateTimeOffset.UtcNow.AddHours(-2);

        await e.Alertas().CrearAsync(e.Alimentador.Id, null, TipoAlerta.Atasco, "El dispensador se atascó.", ocurrida);
        await e.Despachador().DespacharAsync(e.Cola.Publicadas.Single());

        var envio = Assert.Single(e.Email.Envios);
        var hora = CalendarioLocal.Hora(ocurrida, Domain.Entities.Alimentador.ZonaPredeterminada);
        Assert.Contains($"(ocurrió a las {hora})", envio.TextoPlano);
        Assert.Contains(hora, envio.Html);
        Assert.Equal("Spencer · Dispensador atascado", envio.Asunto);
    }

    [Fact]
    public async Task Crear_una_alerta_la_publica_en_la_cola_sin_notificarla()
    {
        using var e = new Escenario();

        await e.Alertas().CrearAsync(
            e.Alimentador.Id, null, TipoAlerta.TolvaBaja, "Queda poco alimento del gato.", DateTimeOffset.UtcNow);

        var alerta = await e.Db.Alertas.SingleAsync();
        Assert.Equal([alerta.Id], e.Cola.Publicadas);
        // El push y el correo los manda el consumidor de la cola, no la petición
        Assert.Empty(e.Push.Envios);
        Assert.Empty(e.Email.Envios);
        Assert.Null(alerta.NotificadaEn);
    }

    [Fact]
    public async Task El_despachador_manda_push_y_correo_y_marca_la_alerta()
    {
        using var e = new Escenario();
        var dueno = await e.Db.Usuarios.FindAsync(Escenario.DuenoId);
        dueno!.ExpoPushToken = "ExponentPushToken[dueno]";
        await e.Db.SaveChangesAsync();

        await e.Alertas().CrearAsync(e.Alimentador.Id, null, TipoAlerta.Atasco, "El dispensador se atascó.", DateTimeOffset.UtcNow);
        await e.Despachador().DespacharAsync(e.Cola.Publicadas.Single());

        var envio = Assert.Single(e.Push.Envios);
        Assert.Equal(["ExponentPushToken[dueno]"], envio.Tokens);
        Assert.Equal("Dispensador atascado", envio.Titulo);
        Assert.Equal("El dispensador se atascó.", envio.Cuerpo);
        Assert.Single(e.Email.Envios);
        Assert.NotNull((await e.Db.Alertas.SingleAsync()).NotificadaEn);
    }

    [Fact]
    public async Task Una_alerta_ya_notificada_no_se_vuelve_a_mandar()
    {
        using var e = new Escenario();

        await e.Alertas().CrearAsync(e.Alimentador.Id, null, TipoAlerta.Atasco, "El dispensador se atascó.", DateTimeOffset.UtcNow);
        var alertaId = e.Cola.Publicadas.Single();
        await e.Despachador().DespacharAsync(alertaId);
        // Service Bus entrega al menos una vez: el mensaje repetido no debe notificar de nuevo
        await e.Despachador().DespacharAsync(alertaId);

        Assert.Single(e.Push.Envios);
        Assert.Single(e.Email.Envios);
    }

    [Fact]
    public async Task Las_preferencias_de_correo_se_guardan()
    {
        using var e = new Escenario();
        var auth = e.Auth();

        Assert.True((await auth.ObtenerPreferenciasAsync()).RecibirAlertasEmail);

        await auth.ActualizarPreferenciasAsync(new ActualizarPreferenciasRequest(false));

        Assert.False((await auth.ObtenerPreferenciasAsync()).RecibirAlertasEmail);
        Assert.False((await e.Db.Usuarios.FindAsync(Escenario.DuenoId))!.RecibirAlertasEmail);
    }
}

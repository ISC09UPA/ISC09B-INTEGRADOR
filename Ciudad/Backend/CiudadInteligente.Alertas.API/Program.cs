using CiudadInteligente.Web;

// MICROSERVICIO DE ALERTAS E INCIDENTES -> App Service ciudad-inteligente-alertas. Alertas, reportes ciudadanos con foto (Blob + Computer Vision) y notificaciones push (Notification Hubs); escucha la cola alertas de Service Bus.
var builder = WebApplication.CreateBuilder(args);

builder.AgregarCruceInteligente(ModuloServicio.Alertas, "alertas");

var app = builder.Build();
await app.UsarCruceInteligenteAsync();

app.Run();

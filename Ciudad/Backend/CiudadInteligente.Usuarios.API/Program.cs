using CiudadInteligente.Web;

// MICROSERVICIO DE USUARIOS Y DISPOSITIVOS -> App Service ciudad-inteligente-usuarios. Login/roles (JWT), estado y control del cruce, comandos a la Raspberry, cámara, estadísticas y entrada HTTP de telemetría (encola en Service Bus).
var builder = WebApplication.CreateBuilder(args);

builder.AgregarCruceInteligente(ModuloServicio.Usuarios | ModuloServicio.Telemetria, "usuarios");

var app = builder.Build();
await app.UsarCruceInteligenteAsync();

app.Run();

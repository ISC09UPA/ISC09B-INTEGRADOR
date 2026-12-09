using CiudadInteligente.Web;

// HOST LOCAL "todo en uno": los 3 microservicios en un solo proceso, con colas en memoria. Para desarrollar y para la demostración sin Azure.
var builder = WebApplication.CreateBuilder(args);

builder.AgregarCruceInteligente(ModuloServicio.Todos, "local");

var app = builder.Build();
await app.UsarCruceInteligenteAsync();

app.Run();

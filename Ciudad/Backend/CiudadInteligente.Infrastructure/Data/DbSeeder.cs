using CiudadInteligente.Application.Seguridad;
using CiudadInteligente.Domain.Entities;
using CiudadInteligente.Domain.Enums;

namespace CiudadInteligente.Infrastructure.Data;

public class OpcionesSemilla
{
    public string CorreoAdmin { get; set; } = "admin@crucesmart.mx";
    public string PasswordAdmin { get; set; } = "12345678";
    public string CorreoCiudadano { get; set; } = "ana@email.com";
    public string PasswordCiudadano { get; set; } = "12345678";
    public string NombreCruce { get; set; } = "Av. Central × Calle Reforma";
    public string DeviceId { get; set; } = "raspberry-cruce-01";

    // Histórico de 7 días (fijo vs adaptativo), alertas y reportes de ejemplo para la demostración
    public bool DatosDemo { get; set; } = true;
}

// Datos iniciales. Cada parte se crea solo si no existe (se puede ejecutar en cada arranque).
public static class DbSeeder
{
    public static void Sembrar(CiudadDbContext db, OpcionesSemilla opciones)
    {
        var ahora = DateTime.UtcNow;

        // ---- Usuarios ----
        if (!db.Usuarios.Any())
        {
            db.Usuarios.AddRange(
                new Usuario
                {
                    Nombre = "Miguel García",
                    Correo = opciones.CorreoAdmin.ToLowerInvariant(),
                    PasswordHash = ContrasenaHasher.Hash(opciones.PasswordAdmin),
                    Rol = RolUsuario.Admin,
                    Detalle = "Centro de Control · Operador 04",
                    CreadoEn = ahora
                },
                new Usuario
                {
                    Nombre = "Ana Martínez",
                    Correo = opciones.CorreoCiudadano.ToLowerInvariant(),
                    PasswordHash = ContrasenaHasher.Hash(opciones.PasswordCiudadano),
                    Rol = RolUsuario.Ciudadano,
                    Detalle = opciones.CorreoCiudadano.ToLowerInvariant(),
                    CreadoEn = ahora
                });
            db.SaveChanges();
        }

        // ---- Cruce con sus 4 carriles ----
        if (db.Cruces.Any()) return;

        var cruce = new Cruce
        {
            Nombre = opciones.NombreCruce,
            DeviceId = opciones.DeviceId,
            Modo = ModoSemaforo.Adaptativo,
            FaseActiva = FaseSemaforo.EsteOeste,
            TiempoVerdeNorteSur = 38,
            TiempoVerdeEsteOeste = 24,
            ActualizadoEn = ahora,
            Carriles =
            {
                new Carril { Numero = 1, Nombre = "Norte", Fase = FaseSemaforo.NorteSur },
                new Carril { Numero = 2, Nombre = "Sur",   Fase = FaseSemaforo.NorteSur },
                new Carril { Numero = 3, Nombre = "Este",  Fase = FaseSemaforo.EsteOeste },
                new Carril { Numero = 4, Nombre = "Oeste", Fase = FaseSemaforo.EsteOeste }
            }
        };

        if (opciones.DatosDemo)
        {
            // estado inicial de ejemplo (fusión IR + cámara ya calculada)
            void Estado(int numero, int enCola, int espera, int densidad, int indice)
            {
                var c = cruce.Carriles.First(x => x.Numero == numero);
                c.EnCola = enCola; c.EsperaSegundos = espera; c.Densidad = densidad; c.IndiceCongestion = indice;
                c.ActualizadoEn = ahora;
            }
            Estado(1, 17, 160, 82, 84);
            Estado(2, 11, 80, 56, 55);
            Estado(3, 5, 45, 31, 28);
            Estado(4, 7, 65, 44, 39);
            cruce.PeatonalSolicitado = true;
            cruce.PeatonalSolicitadoEn = ahora.AddSeconds(-12);
        }

        db.Cruces.Add(cruce);
        db.SaveChanges();

        if (!opciones.DatosDemo) return;

        // ---- Histórico de 7 días en ConteoHora: hasta hace 24 h modo fijo, últimas 24 h adaptativo ----
        var rnd = new Random(7);
        var horaActual = new DateTime(ahora.Year, ahora.Month, ahora.Day, ahora.Hour, 0, 0, DateTimeKind.Utc);
        var conteos = new List<ConteoHora>();

        for (int horasAtras = 24 * 7; horasAtras >= 1; horasAtras--)
        {
            var hora = horaActual.AddHours(-horasAtras);
            var modo = horasAtras > 24 ? ModoSemaforo.Fijo : ModoSemaforo.Adaptativo;
            var horaLocal = hora.AddHours(-6);                       // patrón diario según hora de México
            double pico = Math.Abs(Math.Sin(horaLocal.Hour * Math.PI / 12)); // picos ~6 y ~18 h
            if (horaLocal.Hour is >= 0 and < 5) pico *= 0.3;           // madrugada tranquila

            foreach (var carril in cruce.Carriles)
            {
                int vehiculos = 4 + (int)(20 * pico) + rnd.Next(0, 5) + (carril.Nombre == "Norte" ? 5 : 0);
                decimal espera = modo == ModoSemaforo.Fijo
                    ? 40 + vehiculos * 3.6m + rnd.Next(0, 8)
                    : 30 + vehiculos * 2.3m + rnd.Next(0, 6);

                conteos.Add(new ConteoHora
                {
                    Hora = hora,
                    Carril = carril.Numero,
                    Modo = modo,
                    Vehiculos = vehiculos,
                    EsperaPromedioSeg = Math.Round(espera, 2),
                    MuestrasEspera = vehiculos,
                    DensidadPromedio = Math.Min(100, vehiculos * 3),
                    MuestrasDensidad = 12
                });
            }
        }
        db.ConteoHora.AddRange(conteos);

        // ---- Alertas ----
        if (!db.Alertas.Any())
        {
            db.Alertas.AddRange(
                new Alerta { Tipo = TipoAlerta.Congestion, Severidad = SeveridadAlerta.Alta, Carril = 1, Titulo = "Congestión alta · carril norte", Detalle = "17 vehículos en cola, índice 84 % (sensores IR + cámara)", Fecha = ahora.AddMinutes(-4), Notificada = true },
                new Alerta { Tipo = TipoAlerta.Incidente,  Severidad = SeveridadAlerta.Media, Titulo = "Incidente reportado",  Detalle = "Obstrucción · Automóvil · folio #CS-2801", Fecha = ahora.AddMinutes(-21), Notificada = true },
                new Alerta { Tipo = TipoAlerta.Camara,     Severidad = SeveridadAlerta.Info,  Carril = 3, Titulo = "Visibilidad reducida", Detalle = "Cámara 01 con baja visibilidad", Fecha = ahora.AddMinutes(-46), Notificada = true, Atendida = true },
                new Alerta { Tipo = TipoAlerta.Normal,     Severidad = SeveridadAlerta.Ok,    Titulo = "Flujo normalizado",    Detalle = "Tiempo de espera bajo 2 minutos", Fecha = ahora.AddMinutes(-60), Notificada = true, Atendida = true });
        }

        // ---- Reportes (Incidentes) ----
        var ana = db.Usuarios.FirstOrDefault(u => u.Rol == RolUsuario.Ciudadano);
        if (ana != null && !db.Reportes.Any())
        {
            db.Reportes.AddRange(
                new Reporte { UsuarioId = ana.Id, TipoIncidente = TipoIncidente.Obstruccion,            Clasificacion = "Automóvil",   Confianza = 96, Comentario = "Vehículo detenido en el carril este", FotoRef = "", Fecha = ahora.AddMinutes(-21), Estado = EstadoIncidente.Abierto },
                new Reporte { UsuarioId = ana.Id, TipoIncidente = TipoIncidente.Accidente,              Clasificacion = "Motocicleta", Confianza = 91, Comentario = "Choque menor en la esquina sur",     FotoRef = "", Fecha = ahora.AddMinutes(-54), Estado = EstadoIncidente.Atendido, AtendidoEn = ahora.AddMinutes(-30) },
                new Reporte { UsuarioId = ana.Id, TipoIncidente = TipoIncidente.VehiculoMalEstacionado, Clasificacion = "Camioneta",   Confianza = 88, Comentario = null,                                   FotoRef = "", Fecha = ahora.AddMinutes(-97), Estado = EstadoIncidente.EnRevision });
        }

        db.SaveChanges();
    }
}

namespace CiudadInteligente.Domain.Enums;

// En la base de datos los enums se guardan como texto en minúsculas
// ('admin', 'fijo', 'mal_estacionado'...), igual que en el script de cruce_db.
// Ver Domain/CodigosDb.cs

public enum RolUsuario
{
    Admin = 1,
    Ciudadano = 2
}

public enum ModoSemaforo
{
    Fijo = 1,
    Adaptativo = 2
}

// Fase del cruce: qué par de carriles tiene luz verde
public enum FaseSemaforo
{
    NorteSur = 1,
    EsteOeste = 2
}

public enum TipoAlerta
{
    Congestion = 1,
    Incidente = 2,
    Camara = 3,
    Normal = 4,
    Emergencia = 5,
    Dispositivo = 6
}

public enum SeveridadAlerta
{
    Alta = 1,
    Media = 2,
    Info = 3,
    Ok = 4
}

public enum TipoIncidente
{
    VehiculoMalEstacionado = 1,   // en la base: 'mal_estacionado'
    Accidente = 2,
    Obstruccion = 3
}

public enum EstadoIncidente
{
    Abierto = 1,
    EnRevision = 2,
    Atendido = 3,
    Descartado = 4
}

// Comandos que la app manda a la Raspberry (por IoT Hub o, en local, por consulta HTTP)
public enum TipoComando
{
    CambioModo = 1,
    FaseManual = 2,
    Emergencia = 3,
    PlanAdaptativo = 4
}

public enum EstadoComando
{
    Pendiente = 1,    // creado, esperando a que la Raspberry lo recoja
    Enviado = 2,      // entregado a IoT Hub o leído por la Raspberry
    Confirmado = 3,   // la Raspberry avisó que lo aplicó
    Fallido = 4
}

#!/usr/bin/env python3
"""Agrega el clasificador de Custom Vision al backend (idempotente).

Lo usa Azure/conectar_ia.sh cuando la copia del proyecto es anterior al cambio:
- ConfiguracionAzure.cs: variables CUSTOMVISION_* y el resumen de /salud
- DependencyInjection.cs: usa ClasificadorCustomVision si está configurado
(ClasificadorCustomVision.cs viene aparte, en Servicios/Azure/)
"""
import pathlib
import sys

RAIZ = pathlib.Path(sys.argv[1] if len(sys.argv) > 1 else ".") / "Backend" / "CiudadInteligente.Infrastructure"


def cambiar(ruta, reemplazos):
    texto = ruta.read_text(encoding="utf-8")
    if "UsaCustomVision" in texto:
        print(f"  {ruta.name}: ya tenía Custom Vision")
        return
    crlf = "\r\n" in texto
    for viejo, nuevo in reemplazos:
        if crlf:
            viejo, nuevo = viejo.replace("\n", "\r\n"), nuevo.replace("\n", "\r\n")
        if viejo not in texto:
            sys.exit(f"  {ruta.name}: no encontré el punto donde va el cambio:\n{viejo}")
        texto = texto.replace(viejo, nuevo, 1)
    ruta.write_text(texto, encoding="utf-8")
    print(f"  {ruta.name}: actualizado")


cambiar(RAIZ / "Configuracion" / "ConfiguracionAzure.cs", [
    ('    public string VisionApi { get; init; } = "4.0";       // 4.0 (Image Analysis) o 3.2\n',
     '    public string VisionApi { get; init; } = "4.0";       // 4.0 (Image Analysis) o 3.2\n'
     '\n'
     '    // Modelo propio entrenado en Custom Vision (proyecto "Cruce IA": Carro, moto, chocado)\n'
     '    public string? CustomVisionEndpoint { get; init; }\n'
     '    public string? CustomVisionKey { get; init; }          // clave del recurso de PREDICCIÓN\n'
     '    public string? CustomVisionProjectId { get; init; }\n'
     '    public string CustomVisionIteracion { get; init; } = "cruce-v1";   // nombre de publicación\n'
     '    public double CustomVisionUmbral { get; init; } = 0.45;            // probabilidad mínima (0-1)\n'),
    ('    public bool UsaVision => !string.IsNullOrWhiteSpace(VisionKey) && !string.IsNullOrWhiteSpace(VisionEndpoint);\n',
     '    public bool UsaVision => !string.IsNullOrWhiteSpace(VisionKey) && !string.IsNullOrWhiteSpace(VisionEndpoint);\n'
     '    public bool UsaCustomVision => !string.IsNullOrWhiteSpace(CustomVisionEndpoint) && !string.IsNullOrWhiteSpace(CustomVisionKey)\n'
     '                                   && !string.IsNullOrWhiteSpace(CustomVisionProjectId);\n'),
    ('        VisionApi = Leer(c, "VISION_API") ?? "4.0",\n',
     '        VisionApi = Leer(c, "VISION_API") ?? "4.0",\n'
     '\n'
     '        CustomVisionEndpoint = Leer(c, "CUSTOMVISION_ENDPOINT", "Azure:CustomVision:Endpoint"),\n'
     '        CustomVisionKey = Leer(c, "CUSTOMVISION_KEY", "Azure:CustomVision:Key"),\n'
     '        CustomVisionProjectId = Leer(c, "CUSTOMVISION_PROJECT_ID", "Azure:CustomVision:ProjectId"),\n'
     '        CustomVisionIteracion = Leer(c, "CUSTOMVISION_ITERATION", "Azure:CustomVision:Iteracion") ?? "cruce-v1",\n'
     '        CustomVisionUmbral = double.TryParse(Leer(c, "CUSTOMVISION_UMBRAL"), System.Globalization.NumberStyles.Float,\n'
     '            System.Globalization.CultureInfo.InvariantCulture, out var umbral) && umbral is > 0 and < 1 ? umbral : 0.45,\n'),
    ('        vision = UsaVision ? $"Azure Computer Vision {VisionApi}" : "clasificador simulado",',
     '        vision = UsaCustomVision\n'
     '            ? $"Azure Custom Vision ({CustomVisionIteracion})" + (UsaVision ? $" + Computer Vision {VisionApi} de respaldo" : "")\n'
     '            : UsaVision ? $"Azure Computer Vision {VisionApi}" : "clasificador simulado",'),
])

cambiar(RAIZ / "DependencyInjection.cs", [
    ('        if (azure.UsaVision) services.AddScoped<IClasificadorImagen, ClasificadorAzureVision>();\n'
     '        else services.AddScoped<IClasificadorImagen, ClasificadorSimulado>();',
     '        // 1) modelo propio de Custom Vision (Carro / moto / chocado), con Computer Vision de respaldo si existe\n'
     '        // 2) Computer Vision general  3) simulado\n'
     '        if (azure.UsaVision) services.AddScoped<ClasificadorAzureVision>();\n'
     '        if (azure.UsaCustomVision) services.AddScoped<IClasificadorImagen, ClasificadorCustomVision>();\n'
     '        else if (azure.UsaVision) services.AddScoped<IClasificadorImagen>(sp => sp.GetRequiredService<ClasificadorAzureVision>());\n'
     '        else services.AddScoped<IClasificadorImagen, ClasificadorSimulado>();'),
])

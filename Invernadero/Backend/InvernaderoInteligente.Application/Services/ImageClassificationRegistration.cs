using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

public static class ImageClassificationRegistration
{
    public static IServiceCollection AddImageClassification(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<BlobStorageOptions>(config.GetSection("AzureBlob"));
        services.Configure<CustomVisionOptions>(config.GetSection("CustomVision"));

        // Sin connection string de Blob se usa un servicio de respaldo que
        // devuelve la galería vacía en lugar de lanzar al resolver el servicio
        // (lo que provocaba un 500 en GET /api/images en cada carga inicial).
        if (!string.IsNullOrWhiteSpace(config["AzureBlob:ConnectionString"]))
            services.AddSingleton<IBlobStorageService, BlobStorageService>();
        else
            services.AddSingleton<IBlobStorageService, NullBlobStorageService>();

        // El cliente tipado de Custom Vision valida la configuración en su
        // constructor; sin config se registra un respaldo para que construir
        // el controlador de imágenes no lance (mismo problema que Blob).
        var customVisionListo =
            !string.IsNullOrWhiteSpace(config["CustomVision:Endpoint"]) &&
            !string.IsNullOrWhiteSpace(config["CustomVision:PredictionKey"]) &&
            !string.IsNullOrWhiteSpace(config["CustomVision:ProjectId"]) &&
            !string.IsNullOrWhiteSpace(config["CustomVision:PublishedName"]);
        if (customVisionListo)
            services.AddHttpClient<ICustomVisionClient, CustomVisionClient>();
        else
            services.AddSingleton<ICustomVisionClient, NullCustomVisionClient>();

        services.AddScoped<IImageClassificationService, ImageClassificationService>();
        return services;
    }
}

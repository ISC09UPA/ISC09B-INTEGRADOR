using CiudadInteligente.Domain;
using CiudadInteligente.Domain.Entities;
using CiudadInteligente.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CiudadInteligente.Infrastructure.Data;

// Modelo alineado con cruce_db (Azure SQL). Las tablas Usuarios, Eventos, ConteoHora,
// Alertas e Incidentes conservan los nombres y columnas del script original (con columnas extra).
// EstadoCruce se sustituye por Cruces + Carriles (soporta 4 carriles).
// Script completo para Azure SQL: Database/cruce_db.sql
public class CiudadDbContext : DbContext
{
    public CiudadDbContext(DbContextOptions<CiudadDbContext> options) : base(options)
    {
    }

    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Cruce> Cruces => Set<Cruce>();
    public DbSet<Carril> Carriles => Set<Carril>();
    public DbSet<Evento> Eventos => Set<Evento>();
    public DbSet<ConteoHora> ConteoHora => Set<ConteoHora>();
    public DbSet<Alerta> Alertas => Set<Alerta>();
    public DbSet<Reporte> Reportes => Set<Reporte>();
    public DbSet<Comando> Comandos => Set<Comando>();
    public DbSet<DispositivoNotificacion> DispositivosNotificacion => Set<DispositivoNotificacion>();

    // Todas las fechas se guardan y se leen como UTC (SQLite no guarda el "Kind")
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<FechaUtcConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<FechaUtcNulaConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Usuario>(e =>
        {
            e.ToTable("Usuarios", t => t.HasCheckConstraint("CK_Usuarios_Rol", "Rol IN ('admin','ciudadano')"));
            e.HasKey(u => u.Id);
            e.Property(u => u.Correo).HasColumnName("Email").HasMaxLength(150).IsRequired();
            e.HasIndex(u => u.Correo).IsUnique();
            e.Property(u => u.PasswordHash).HasMaxLength(200).IsRequired();
            e.Property(u => u.Nombre).HasMaxLength(100).IsRequired();
            e.Property(u => u.Rol).HasConversion(new CodigoConverter<RolUsuario>()).HasMaxLength(20);
            e.Property(u => u.Detalle).HasMaxLength(200);
            e.Property(u => u.CreadoEn).IsRequired();
        });

        modelBuilder.Entity<Cruce>(e =>
        {
            e.ToTable("Cruces");
            e.HasKey(c => c.Id);
            e.Property(c => c.Nombre).HasMaxLength(120).IsRequired();
            e.Property(c => c.DeviceId).HasMaxLength(50).IsRequired();
            e.HasIndex(c => c.DeviceId).IsUnique();
            e.Property(c => c.Modo).HasConversion(new CodigoConverter<ModoSemaforo>()).HasMaxLength(15);
            e.Property(c => c.FaseActiva).HasConversion<string>().HasMaxLength(30);
            e.Property(c => c.UltimaCapturaRef).HasMaxLength(400);
            e.Ignore(c => c.TiempoVerdeActual);
            e.HasMany(c => c.Carriles)
                .WithOne(c => c.Cruce)
                .HasForeignKey(c => c.CruceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Carril>(e =>
        {
            e.ToTable("Carriles");
            e.HasKey(c => c.Id);
            e.HasIndex(c => new { c.CruceId, c.Numero }).IsUnique();
            e.Property(c => c.Nombre).HasMaxLength(20).IsRequired();
            e.Property(c => c.Fase).HasConversion<string>().HasMaxLength(30);
        });

        modelBuilder.Entity<Evento>(e =>
        {
            e.ToTable("Eventos");
            e.HasKey(x => x.Id);
            e.Property(x => x.DeviceId).HasMaxLength(50).IsRequired();
            e.Property(x => x.Tipo).HasMaxLength(30).IsRequired();
            e.Property(x => x.Modo).HasMaxLength(15);
            e.Property(x => x.Fase).HasMaxLength(30);
            e.Property(x => x.EsperaSeg).HasPrecision(8, 2);
            e.HasIndex(x => x.Fecha).HasDatabaseName("IX_Eventos_Fecha");
        });

        modelBuilder.Entity<ConteoHora>(e =>
        {
            e.ToTable("ConteoHora");
            e.HasKey(x => x.Id);
            e.Property(x => x.Modo).HasConversion(new CodigoConverter<ModoSemaforo>()).HasMaxLength(15);
            e.Property(x => x.EsperaPromedioSeg).HasPrecision(8, 2);
            e.Property(x => x.DensidadPromedio).HasPrecision(5, 2);
            e.HasIndex(x => new { x.Hora, x.Carril, x.Modo }).IsUnique().HasDatabaseName("UQ_ConteoHora");
        });

        modelBuilder.Entity<Alerta>(e =>
        {
            e.ToTable("Alertas");
            e.HasKey(a => a.Id);
            e.Property(a => a.Tipo).HasConversion(new CodigoConverter<TipoAlerta>()).HasMaxLength(30);
            e.Property(a => a.Severidad).HasConversion(new CodigoConverter<SeveridadAlerta>()).HasMaxLength(20);
            e.Property(a => a.Titulo).HasMaxLength(120).IsRequired();
            e.Property(a => a.Detalle).HasColumnName("Mensaje").HasMaxLength(300).IsRequired();
            e.HasIndex(a => a.Fecha);
        });

        modelBuilder.Entity<Reporte>(e =>
        {
            e.ToTable("Incidentes", t => t.HasCheckConstraint("CK_Incidentes_Tipo",
                "TipoIncidente IN ('mal_estacionado','accidente','obstruccion')"));
            e.HasKey(r => r.Id);
            e.Ignore(r => r.Folio);
            e.Property(r => r.TipoIncidente).HasConversion(new CodigoConverter<TipoIncidente>()).HasMaxLength(30);
            e.Property(r => r.Clasificacion).HasColumnName("TipoVehiculo").HasMaxLength(30);
            e.Property(r => r.Confianza).HasPrecision(5, 2);
            e.Property(r => r.FotoRef).HasColumnName("UrlFoto").HasMaxLength(400).IsRequired();
            e.Property(r => r.Comentario).HasColumnName("Descripcion").HasMaxLength(500);
            e.Property(r => r.Estado).HasConversion(new CodigoConverter<EstadoIncidente>()).HasMaxLength(20);
            e.HasOne(r => r.Usuario)
                .WithMany()
                .HasForeignKey(r => r.UsuarioId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(r => r.Fecha);
        });

        modelBuilder.Entity<Comando>(e =>
        {
            e.ToTable("Comandos");
            e.HasKey(c => c.Id);
            e.Property(c => c.DeviceId).HasMaxLength(50).IsRequired();
            e.Property(c => c.Tipo).HasConversion(new CodigoConverter<TipoComando>()).HasMaxLength(30);
            e.Property(c => c.Estado).HasConversion(new CodigoConverter<EstadoComando>()).HasMaxLength(20);
            e.Property(c => c.Datos).HasMaxLength(1000).IsRequired();
            e.HasIndex(c => new { c.DeviceId, c.Estado });
        });

        modelBuilder.Entity<DispositivoNotificacion>(e =>
        {
            e.ToTable("DispositivosNotificacion");
            e.HasKey(d => d.Id);
            e.Property(d => d.Token).HasMaxLength(500).IsRequired();
            e.HasIndex(d => d.Token).IsUnique();
            e.Property(d => d.TipoToken).HasMaxLength(10).IsRequired();
            e.Property(d => d.Plataforma).HasMaxLength(10).IsRequired();
            e.HasOne(d => d.Usuario)
                .WithMany()
                .HasForeignKey(d => d.UsuarioId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}

// Enum <-> texto en minúsculas ('admin', 'fijo', 'mal_estacionado'...)
public class CodigoConverter<TEnum> : ValueConverter<TEnum, string> where TEnum : struct, Enum
{
    public CodigoConverter() : base(
        v => CodigosDb.ACodigo(v),
        s => CodigosDb.DeCodigo<TEnum>(s))
    {
    }
}

public class FechaUtcConverter : ValueConverter<DateTime, DateTime>
{
    public FechaUtcConverter() : base(
        v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
    {
    }
}

public class FechaUtcNulaConverter : ValueConverter<DateTime?, DateTime?>
{
    public FechaUtcNulaConverter() : base(
        v => v.HasValue ? (v.Value.Kind == DateTimeKind.Utc ? v.Value : v.Value.ToUniversalTime()) : v,
        v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v)
    {
    }
}

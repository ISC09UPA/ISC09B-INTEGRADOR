using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InvernaderoInteligente.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Actuadores",
                columns: table => new
                {
                    id_Actuador = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    nombre = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    tipo = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    estado_Actual = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Actuadores", x => x.id_Actuador);
                });

            migrationBuilder.CreateTable(
                name: "Clasificaciones",
                columns: table => new
                {
                    id_Clasificacion = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    blobName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    topTag = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    topProbability = table.Column<double>(type: "float", nullable: false),
                    fecha_Clasificacion = table.Column<DateTime>(type: "datetime", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clasificaciones", x => x.id_Clasificacion);
                });

            migrationBuilder.CreateTable(
                name: "ConfiguracionRiego",
                columns: table => new
                {
                    id_Configuracion = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    automatico = table.Column<bool>(type: "bit", nullable: false),
                    umbral = table.Column<double>(type: "float", nullable: false),
                    umbralMin = table.Column<double>(type: "float", nullable: false),
                    umbralMax = table.Column<double>(type: "float", nullable: false),
                    bombaEstado = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    segundosRestantes = table.Column<int>(type: "int", nullable: false),
                    focoEncendido = table.Column<bool>(type: "bit", nullable: false),
                    ventanasAbiertas = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfiguracionRiego", x => x.id_Configuracion);
                });

            migrationBuilder.CreateTable(
                name: "Cultivos",
                columns: table => new
                {
                    id_Cultivo = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    nombre = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    humedad_Min = table.Column<double>(type: "float", nullable: false),
                    humedad_Max = table.Column<double>(type: "float", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Cultivos", x => x.id_Cultivo);
                });

            migrationBuilder.CreateTable(
                name: "Especies",
                columns: table => new
                {
                    id_Planta = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    nombre = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Especies", x => x.id_Planta);
                });

            migrationBuilder.CreateTable(
                name: "EventosRiego",
                columns: table => new
                {
                    id_Evento = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    tipo = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    duracionSeg = table.Column<int>(type: "int", nullable: false),
                    litros = table.Column<double>(type: "float", nullable: false),
                    fecha = table.Column<DateTime>(type: "datetime", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EventosRiego", x => x.id_Evento);
                });

            migrationBuilder.CreateTable(
                name: "Predicciones",
                columns: table => new
                {
                    id_Prediccion = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    dispositivo = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    maceta = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    regar = table.Column<string>(type: "nvarchar(2)", maxLength: 2, nullable: false),
                    fecha_Prediccion = table.Column<DateTime>(type: "datetime", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Predicciones", x => x.id_Prediccion);
                });

            migrationBuilder.CreateTable(
                name: "Tipo_Sensor",
                columns: table => new
                {
                    id_T_Sensor = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    fecha_Despliegue = table.Column<DateTime>(type: "date", nullable: false),
                    nombre = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    unidad_Medida = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tipo_Sensor", x => x.id_T_Sensor);
                });

            migrationBuilder.CreateTable(
                name: "Usuarios",
                columns: table => new
                {
                    id_Usuario = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    correo = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    contrasena = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    nombre = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    rol = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false, defaultValue: "Usuario"),
                    fecha_Registro = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Usuarios", x => x.id_Usuario);
                });

            migrationBuilder.CreateTable(
                name: "Maceta",
                columns: table => new
                {
                    id_Maceta = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    id_Cultivo = table.Column<int>(type: "int", nullable: false),
                    id_Planta = table.Column<int>(type: "int", nullable: false),
                    etiqueta = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    Fecha_Siembra = table.Column<DateTime>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Maceta", x => x.id_Maceta);
                    table.ForeignKey(
                        name: "FK_Maceta_Cultivos_id_Cultivo",
                        column: x => x.id_Cultivo,
                        principalTable: "Cultivos",
                        principalColumn: "id_Cultivo",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Maceta_Especies_id_Planta",
                        column: x => x.id_Planta,
                        principalTable: "Especies",
                        principalColumn: "id_Planta",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "His_Riesgos",
                columns: table => new
                {
                    id_Historial = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    id_Maceta = table.Column<int>(type: "int", nullable: false),
                    id_Actuador = table.Column<int>(type: "int", nullable: false),
                    duracion_Seg = table.Column<double>(type: "float", nullable: false),
                    disparador_Por = table.Column<bool>(type: "bit", nullable: false),
                    fecha_R_hora = table.Column<DateTime>(type: "datetime", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_His_Riesgos", x => x.id_Historial);
                    table.ForeignKey(
                        name: "FK_His_Riesgos_Actuadores_id_Actuador",
                        column: x => x.id_Actuador,
                        principalTable: "Actuadores",
                        principalColumn: "id_Actuador",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_His_Riesgos_Maceta_id_Maceta",
                        column: x => x.id_Maceta,
                        principalTable: "Maceta",
                        principalColumn: "id_Maceta",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Sensores",
                columns: table => new
                {
                    id_Sensor = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    id_T_Sensor = table.Column<int>(type: "int", nullable: false),
                    id_Maceta = table.Column<int>(type: "int", nullable: false),
                    codigo_hardware = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    estado = table.Column<DateTime>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sensores", x => x.id_Sensor);
                    table.ForeignKey(
                        name: "FK_Sensores_Maceta_id_Maceta",
                        column: x => x.id_Maceta,
                        principalTable: "Maceta",
                        principalColumn: "id_Maceta",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Sensores_Tipo_Sensor_id_T_Sensor",
                        column: x => x.id_T_Sensor,
                        principalTable: "Tipo_Sensor",
                        principalColumn: "id_T_Sensor",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Lectura",
                columns: table => new
                {
                    id_Lectura = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    id_Sensor = table.Column<int>(type: "int", nullable: false),
                    valor = table.Column<double>(type: "float", nullable: false),
                    fecha_L_Hora = table.Column<DateTime>(type: "datetime", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Lectura", x => x.id_Lectura);
                    table.ForeignKey(
                        name: "FK_Lectura_Sensores_id_Sensor",
                        column: x => x.id_Sensor,
                        principalTable: "Sensores",
                        principalColumn: "id_Sensor",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_His_Riesgos_id_Actuador",
                table: "His_Riesgos",
                column: "id_Actuador");

            migrationBuilder.CreateIndex(
                name: "IX_His_Riesgos_id_Maceta",
                table: "His_Riesgos",
                column: "id_Maceta");

            migrationBuilder.CreateIndex(
                name: "IX_Lectura_id_Sensor",
                table: "Lectura",
                column: "id_Sensor");

            migrationBuilder.CreateIndex(
                name: "IX_Maceta_id_Cultivo",
                table: "Maceta",
                column: "id_Cultivo");

            migrationBuilder.CreateIndex(
                name: "IX_Maceta_id_Planta",
                table: "Maceta",
                column: "id_Planta");

            migrationBuilder.CreateIndex(
                name: "IX_Sensores_id_Maceta",
                table: "Sensores",
                column: "id_Maceta");

            migrationBuilder.CreateIndex(
                name: "IX_Sensores_id_T_Sensor",
                table: "Sensores",
                column: "id_T_Sensor");

            migrationBuilder.CreateIndex(
                name: "IX_Usuarios_correo",
                table: "Usuarios",
                column: "correo",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "Clasificaciones");
            migrationBuilder.DropTable(name: "ConfiguracionRiego");
            migrationBuilder.DropTable(name: "EventosRiego");
            migrationBuilder.DropTable(name: "Predicciones");
            migrationBuilder.DropTable(name: "Lectura");
            migrationBuilder.DropTable(name: "His_Riesgos");
            migrationBuilder.DropTable(name: "Sensores");
            migrationBuilder.DropTable(name: "Usuarios");
            migrationBuilder.DropTable(name: "Maceta");
            migrationBuilder.DropTable(name: "Actuadores");
            migrationBuilder.DropTable(name: "Tipo_Sensor");
            migrationBuilder.DropTable(name: "Cultivos");
            migrationBuilder.DropTable(name: "Especies");
        }
    }
}

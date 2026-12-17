using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MecaniCar360.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Categorias",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nombre = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Descripcion = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Categorias", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ConfiguracionNegocio",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nombre = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Cuit = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Direccion = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Telefono = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Email = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Logo = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    LogoTipoContenido = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    FechaActualizacion = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfiguracionNegocio", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ConfiguracionRecepcion",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    CupoDiario = table.Column<int>(type: "int", nullable: false),
                    ToleranciaMinutos = table.Column<int>(type: "int", nullable: false),
                    ZonaHoraria = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfiguracionRecepcion", x => x.Id);
                    table.CheckConstraint("CK_ConfiguracionRecepcion_Cupo", "[CupoDiario] >= 0");
                    table.CheckConstraint("CK_ConfiguracionRecepcion_Tolerancia", "[ToleranciaMinutos] BETWEEN 0 AND 1440");
                    table.CheckConstraint("CK_ConfiguracionRecepcion_Unica", "[Id] = 1");
                });

            migrationBuilder.CreateTable(
                name: "CuposRecepcionFecha",
                columns: table => new
                {
                    Fecha = table.Column<DateTime>(type: "date", nullable: false),
                    Cupo = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CuposRecepcionFecha", x => x.Fecha);
                    table.CheckConstraint("CK_CuposRecepcionFecha_Cupo", "[Cupo] >= 0");
                });

            migrationBuilder.CreateTable(
                name: "DigitosVerificadoresVerticales",
                columns: table => new
                {
                    NombreEntidad = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    VersionAlgoritmo = table.Column<int>(type: "int", nullable: false),
                    Valor = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    CantidadRegistros = table.Column<long>(type: "bigint", nullable: false),
                    FechaActualizacionUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DigitosVerificadoresVerticales", x => x.NombreEntidad);
                    table.CheckConstraint("CK_DVV_Cantidad", "[CantidadRegistros] >= 0");
                    table.CheckConstraint("CK_DVV_Valor", "DATALENGTH([Valor]) = 64 AND [Valor] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%'");
                    table.CheckConstraint("CK_DVV_Version", "[VersionAlgoritmo] > 0");
                });

            migrationBuilder.CreateTable(
                name: "Familias",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nombre = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Descripcion = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: true),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    FamiliaPadreId = table.Column<int>(type: "int", nullable: true),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Familias", x => x.Id);
                    table.CheckConstraint("CK_Familias_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.ForeignKey(
                        name: "FK_Familias_Familias_FamiliaPadreId",
                        column: x => x.FamiliaPadreId,
                        principalTable: "Familias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Marcas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nombre = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Marcas", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Patentes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nombre = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Descripcion = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: true),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Patentes", x => x.Id);
                    table.CheckConstraint("CK_Patentes_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                });

            migrationBuilder.CreateTable(
                name: "Personas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nombre = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Apellido = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Dni = table.Column<string>(type: "nvarchar(15)", maxLength: 15, nullable: true),
                    Telefono = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Personas", x => x.Id);
                    table.CheckConstraint("CK_Personas_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                });

            migrationBuilder.CreateTable(
                name: "Proveedores",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nombre = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Apellido = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Telefono = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Email = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()"),
                    Activo = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Proveedores", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Roles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nombre = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    EsRolCliente = table.Column<bool>(type: "bit", nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Roles", x => x.Id);
                    table.CheckConstraint("CK_Roles_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                });

            migrationBuilder.CreateTable(
                name: "Repuestos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SKU = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Nombre = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Marca = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Modelo = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Compatibilidad = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    PrecioVenta = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CategoriaId = table.Column<int>(type: "int", nullable: true),
                    StockActual = table.Column<int>(type: "int", nullable: false),
                    StockMinimo = table.Column<int>(type: "int", nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    Recuperable = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    FechaCreacion = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()"),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Repuestos", x => x.Id);
                    table.CheckConstraint("CK_Repuestos_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.CheckConstraint("CK_Repuestos_StockActual", "[StockActual] >= 0");
                    table.CheckConstraint("CK_Repuestos_StockMinimo", "[StockMinimo] >= 0");
                    table.ForeignKey(
                        name: "FK_Repuestos_Categorias_CategoriaId",
                        column: x => x.CategoriaId,
                        principalTable: "Categorias",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Modelos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nombre = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()"),
                    MarcaId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Modelos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Modelos_Marcas_MarcaId",
                        column: x => x.MarcaId,
                        principalTable: "Marcas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FamiliaPatentes",
                columns: table => new
                {
                    FamiliaId = table.Column<int>(type: "int", nullable: false),
                    PatenteId = table.Column<int>(type: "int", nullable: false),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FamiliaPatentes", x => new { x.FamiliaId, x.PatenteId });
                    table.CheckConstraint("CK_FamiliaPatentes_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.ForeignKey(
                        name: "FK_FamiliaPatentes_Familias_FamiliaId",
                        column: x => x.FamiliaId,
                        principalTable: "Familias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FamiliaPatentes_Patentes_PatenteId",
                        column: x => x.PatenteId,
                        principalTable: "Patentes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AutorregistrosCliente",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PersonaId = table.Column<int>(type: "int", nullable: false),
                    EmailNormalizado = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    FechaSolicitud = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FechaVencimiento = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FechaReservaRecordatorio = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FechaRecordatorioEnviado = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FechaCierre = table.Column<DateTime>(type: "datetime2", nullable: true),
                    MotivoCierre = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AutorregistrosCliente", x => x.Id);
                    table.CheckConstraint("CK_AutorregistrosCliente_Vencimiento", "[FechaVencimiento] > [FechaSolicitud]");
                    table.ForeignKey(
                        name: "FK_AutorregistrosCliente_Personas_PersonaId",
                        column: x => x.PersonaId,
                        principalTable: "Personas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Notificaciones",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PersonaId = table.Column<int>(type: "int", nullable: false),
                    Titulo = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Mensaje = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Leida = table.Column<bool>(type: "bit", nullable: false),
                    TipoRecurso = table.Column<int>(type: "int", nullable: true),
                    RecursoId = table.Column<int>(type: "int", nullable: true),
                    Fecha = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notificaciones", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Notificaciones_Personas_PersonaId",
                        column: x => x.PersonaId,
                        principalTable: "Personas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Usuarios",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Username = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    EmailLogin = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    PasswordHash = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    SecurityStamp = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    PrimerLogin = table.Column<bool>(type: "bit", nullable: false),
                    PersonaId = table.Column<int>(type: "int", nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Usuarios", x => x.Id);
                    table.CheckConstraint("CK_Usuarios_CredencialLocal", "[PasswordHash] IS NULL OR LEN(LTRIM(RTRIM([PasswordHash]))) > 0");
                    table.CheckConstraint("CK_Usuarios_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.ForeignKey(
                        name: "FK_Usuarios_Personas_PersonaId",
                        column: x => x.PersonaId,
                        principalTable: "Personas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RolFamilias",
                columns: table => new
                {
                    RolId = table.Column<int>(type: "int", nullable: false),
                    FamiliaId = table.Column<int>(type: "int", nullable: false),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RolFamilias", x => new { x.RolId, x.FamiliaId });
                    table.CheckConstraint("CK_RolFamilias_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.ForeignKey(
                        name: "FK_RolFamilias_Familias_FamiliaId",
                        column: x => x.FamiliaId,
                        principalTable: "Familias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RolFamilias_Roles_RolId",
                        column: x => x.RolId,
                        principalTable: "Roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProveedorRepuestos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProveedorId = table.Column<int>(type: "int", nullable: false),
                    RepuestoId = table.Column<int>(type: "int", nullable: false),
                    PrecioCompraActual = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CodigoProveedor = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Principal = table.Column<bool>(type: "bit", nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    FechaBaja = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProveedorRepuestos", x => x.Id);
                    table.UniqueConstraint("AK_ProveedorRepuestos_Id_RepuestoId", x => new { x.Id, x.RepuestoId });
                    table.ForeignKey(
                        name: "FK_ProveedorRepuestos_Proveedores_ProveedorId",
                        column: x => x.ProveedorId,
                        principalTable: "Proveedores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProveedorRepuestos_Repuestos_RepuestoId",
                        column: x => x.RepuestoId,
                        principalTable: "Repuestos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RepuestoModeloCompatible",
                columns: table => new
                {
                    RepuestoId = table.Column<int>(type: "int", nullable: false),
                    ModeloId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RepuestoModeloCompatible", x => new { x.RepuestoId, x.ModeloId });
                    table.ForeignKey(
                        name: "FK_RepuestoModeloCompatible_Modelos_ModeloId",
                        column: x => x.ModeloId,
                        principalTable: "Modelos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RepuestoModeloCompatible_Repuestos_RepuestoId",
                        column: x => x.RepuestoId,
                        principalTable: "Repuestos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Vehiculos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Patente = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Vin = table.Column<string>(type: "nvarchar(17)", maxLength: 17, nullable: true),
                    MarcaId = table.Column<int>(type: "int", nullable: true),
                    ModeloId = table.Column<int>(type: "int", nullable: true),
                    MarcaManual = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ModeloManual = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Anio = table.Column<int>(type: "int", nullable: false),
                    Color = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Motor = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Version = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Kilometraje = table.Column<int>(type: "int", nullable: true),
                    FechaCreacion = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()"),
                    Activo = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Vehiculos", x => x.Id);
                    table.CheckConstraint("CK_Vehiculos_ReferenciaCatalogoManual", "([MarcaId] IS NOT NULL AND [MarcaManual] IS NULL AND (([ModeloId] IS NOT NULL AND [ModeloManual] IS NULL) OR ([ModeloId] IS NULL AND [ModeloManual] IS NOT NULL AND LEN(LTRIM(RTRIM([ModeloManual]))) > 0))) OR ([MarcaId] IS NULL AND [ModeloId] IS NULL AND [MarcaManual] IS NOT NULL AND LEN(LTRIM(RTRIM([MarcaManual]))) > 0 AND [ModeloManual] IS NOT NULL AND LEN(LTRIM(RTRIM([ModeloManual]))) > 0)");
                    table.ForeignKey(
                        name: "FK_Vehiculos_Marcas_MarcaId",
                        column: x => x.MarcaId,
                        principalTable: "Marcas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Vehiculos_Modelos_ModeloId",
                        column: x => x.ModeloId,
                        principalTable: "Modelos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CambiosEmailCliente",
                columns: table => new
                {
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    NuevoEmail = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    StampHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FechaExpiracion = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FechaConsumida = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FechaInvalidacion = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CambiosEmailCliente", x => x.UsuarioId);
                    table.CheckConstraint("CK_CambiosEmailCliente_Vigencia", "[FechaExpiracion] > [FechaCreacion]");
                    table.ForeignKey(
                        name: "FK_CambiosEmailCliente_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EnlacesPasswordCliente",
                columns: table => new
                {
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    StampHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    EmailHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    TeniaPassword = table.Column<bool>(type: "bit", nullable: false),
                    Finalidad = table.Column<int>(type: "int", nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FechaExpiracion = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FechaConsumida = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FechaInvalidacion = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnlacesPasswordCliente", x => x.UsuarioId);
                    table.CheckConstraint("CK_EnlacesPasswordCliente_Vigencia", "[Finalidad] IN (1,2,3) AND [FechaExpiracion] > [FechaCreacion]");
                    table.ForeignKey(
                        name: "FK_EnlacesPasswordCliente_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "IntentosAcceso",
                columns: table => new
                {
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    Fallidos = table.Column<int>(type: "int", nullable: false),
                    UltimoFalloUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    BloqueadoHastaUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IntentosAcceso", x => x.UsuarioId);
                    table.CheckConstraint("CK_IntentosAcceso_Fallidos", "[Fallidos] >= 0");
                    table.ForeignKey(
                        name: "FK_IntentosAcceso_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "InvitacionesCliente",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PersonaId = table.Column<int>(type: "int", nullable: false),
                    EmailDestino = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    TokenHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false, collation: "Latin1_General_100_BIN2"),
                    FechaCreacion = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FechaExpiracion = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FechaConsumida = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FechaInvalidacion = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EmitidaPorUsuarioId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InvitacionesCliente", x => x.Id);
                    table.CheckConstraint("CK_InvitacionesCliente_Vigencia", "[FechaExpiracion] > [FechaCreacion] AND [FechaExpiracion] <= DATEADD(hour, 48, [FechaCreacion])");
                    table.ForeignKey(
                        name: "FK_InvitacionesCliente_Personas_PersonaId",
                        column: x => x.PersonaId,
                        principalTable: "Personas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InvitacionesCliente_Usuarios_EmitidaPorUsuarioId",
                        column: x => x.EmitidaPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OrdenesCompra",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Numero = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    TipoDocumento = table.Column<int>(type: "int", nullable: false),
                    Estado = table.Column<int>(type: "int", nullable: false),
                    Fecha = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ProveedorId = table.Column<int>(type: "int", nullable: false),
                    RegistradaPorUsuarioId = table.Column<int>(type: "int", nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Observaciones = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    FechaConfirmacion = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrdenesCompra", x => x.Id);
                    table.CheckConstraint("CK_OrdenesCompra_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.ForeignKey(
                        name: "FK_OrdenesCompra_Proveedores_ProveedorId",
                        column: x => x.ProveedorId,
                        principalTable: "Proveedores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrdenesCompra_Usuarios_RegistradaPorUsuarioId",
                        column: x => x.RegistradaPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PersonaPatentes",
                columns: table => new
                {
                    PersonaId = table.Column<int>(type: "int", nullable: false),
                    PatenteId = table.Column<int>(type: "int", nullable: false),
                    Efecto = table.Column<byte>(type: "tinyint", nullable: false),
                    Motivo = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    FechaUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    OtorgadoPorUsuarioId = table.Column<int>(type: "int", nullable: false),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PersonaPatentes", x => new { x.PersonaId, x.PatenteId });
                    table.CheckConstraint("CK_PersonaPatentes_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.CheckConstraint("CK_PersonaPatentes_Efecto", "[Efecto] IN (1, 2)");
                    table.CheckConstraint("CK_PersonaPatentes_Motivo", "LEN(LTRIM(RTRIM([Motivo]))) >= 10");
                    table.ForeignKey(
                        name: "FK_PersonaPatentes_Patentes_PatenteId",
                        column: x => x.PatenteId,
                        principalTable: "Patentes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PersonaPatentes_Personas_PersonaId",
                        column: x => x.PersonaId,
                        principalTable: "Personas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PersonaPatentes_Usuarios_OtorgadoPorUsuarioId",
                        column: x => x.OtorgadoPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PersonaRoles",
                columns: table => new
                {
                    PersonaId = table.Column<int>(type: "int", nullable: false),
                    RolId = table.Column<int>(type: "int", nullable: false),
                    FechaAlta = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FechaBaja = table.Column<DateTime>(type: "datetime2", nullable: true),
                    OtorgadoPorUsuarioId = table.Column<int>(type: "int", nullable: true),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PersonaRoles", x => new { x.PersonaId, x.RolId });
                    table.CheckConstraint("CK_PersonaRoles_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.ForeignKey(
                        name: "FK_PersonaRoles_Personas_PersonaId",
                        column: x => x.PersonaId,
                        principalTable: "Personas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PersonaRoles_Roles_RolId",
                        column: x => x.RolId,
                        principalTable: "Roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PersonaRoles_Usuarios_OtorgadoPorUsuarioId",
                        column: x => x.OtorgadoPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "SesionesAuditoria",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    RolesInicio = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    InicioUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CierreUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    MotivoCierre = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SesionesAuditoria", x => x.Id);
                    table.UniqueConstraint("AK_SesionesAuditoria_Id_UsuarioId", x => new { x.Id, x.UsuarioId });
                    table.CheckConstraint("CK_SesionesAuditoria_Cierre", "([CierreUtc] IS NULL AND [MotivoCierre] IS NULL) OR ([CierreUtc] IS NOT NULL AND [CierreUtc] >= [InicioUtc] AND [MotivoCierre] IS NOT NULL)");
                    table.CheckConstraint("CK_SesionesAuditoria_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.ForeignKey(
                        name: "FK_SesionesAuditoria_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LotesRepuesto",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CodigoLote = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    RepuestoId = table.Column<int>(type: "int", nullable: false),
                    ProveedorRepuestoId = table.Column<int>(type: "int", nullable: false),
                    CantidadIngresada = table.Column<int>(type: "int", nullable: false),
                    CantidadDisponible = table.Column<int>(type: "int", nullable: false),
                    PrecioCompra = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    FechaIngreso = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LotesRepuesto", x => x.Id);
                    table.CheckConstraint("CK_LotesRepuesto_CantidadDisponible", "[CantidadDisponible] >= 0 AND [CantidadDisponible] <= [CantidadIngresada]");
                    table.CheckConstraint("CK_LotesRepuesto_CantidadIngresada", "[CantidadIngresada] > 0");
                    table.CheckConstraint("CK_LotesRepuesto_CodigoLote", "LEN(LTRIM(RTRIM([CodigoLote]))) > 0");
                    table.CheckConstraint("CK_LotesRepuesto_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.CheckConstraint("CK_LotesRepuesto_PrecioCompra", "[PrecioCompra] > 0");
                    table.ForeignKey(
                        name: "FK_LotesRepuesto_ProveedorRepuestos_ProveedorRepuestoId_RepuestoId",
                        columns: x => new { x.ProveedorRepuestoId, x.RepuestoId },
                        principalTable: "ProveedorRepuestos",
                        principalColumns: new[] { "Id", "RepuestoId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LotesRepuesto_Repuestos_RepuestoId",
                        column: x => x.RepuestoId,
                        principalTable: "Repuestos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DominiosVehiculares",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    VehiculoId = table.Column<int>(type: "int", nullable: false),
                    PersonaId = table.Column<int>(type: "int", nullable: false),
                    FechaDesde = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()"),
                    FechaHasta = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DominiosVehiculares", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DominiosVehiculares_Personas_PersonaId",
                        column: x => x.PersonaId,
                        principalTable: "Personas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DominiosVehiculares_Vehiculos_VehiculoId",
                        column: x => x.VehiculoId,
                        principalTable: "Vehiculos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Turnos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    VehiculoId = table.Column<int>(type: "int", nullable: true),
                    ClienteId = table.Column<int>(type: "int", nullable: false),
                    Tipo = table.Column<int>(type: "int", nullable: false),
                    Motivo = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    FechaInicio = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Estado = table.Column<int>(type: "int", nullable: false),
                    Observaciones = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    FechaCreacion = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()"),
                    CreadoPorUsuarioId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Turnos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Turnos_Personas_ClienteId",
                        column: x => x.ClienteId,
                        principalTable: "Personas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Turnos_Usuarios_CreadoPorUsuarioId",
                        column: x => x.CreadoPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Turnos_Vehiculos_VehiculoId",
                        column: x => x.VehiculoId,
                        principalTable: "Vehiculos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OrdenCompraItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrdenCompraId = table.Column<int>(type: "int", nullable: false),
                    RepuestoId = table.Column<int>(type: "int", nullable: false),
                    Cantidad = table.Column<int>(type: "int", nullable: false),
                    PrecioCompra = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    PrecioVenta = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrdenCompraItems", x => x.Id);
                    table.CheckConstraint("CK_OrdenCompraItems_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.ForeignKey(
                        name: "FK_OrdenCompraItems_OrdenesCompra_OrdenCompraId",
                        column: x => x.OrdenCompraId,
                        principalTable: "OrdenesCompra",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrdenCompraItems_Repuestos_RepuestoId",
                        column: x => x.RepuestoId,
                        principalTable: "Repuestos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Auditorias",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UsuarioId = table.Column<int>(type: "int", nullable: true),
                    Accion = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Entidad = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    EntidadId = table.Column<int>(type: "int", nullable: true),
                    Descripcion = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Fecha = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()"),
                    FechaUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Resultado = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: true),
                    SesionAuditoriaId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Auditorias", x => x.Id);
                    table.CheckConstraint("CK_Auditorias_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.CheckConstraint("CK_Auditorias_Resultado", "[Resultado] IS NULL OR [Resultado] IN ('Exito','Rechazado','Fallo')");
                    table.CheckConstraint("CK_Auditorias_Sesion", "[SesionAuditoriaId] IS NULL OR ([UsuarioId] IS NOT NULL AND [FechaUtc] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_Auditorias_SesionesAuditoria_SesionAuditoriaId_UsuarioId",
                        columns: x => new { x.SesionAuditoriaId, x.UsuarioId },
                        principalTable: "SesionesAuditoria",
                        principalColumns: new[] { "Id", "UsuarioId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Auditorias_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "IngresosVehiculo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TurnoId = table.Column<int>(type: "int", nullable: false),
                    VehiculoId = table.Column<int>(type: "int", nullable: false),
                    RegistradoPorUsuarioId = table.Column<int>(type: "int", nullable: false),
                    ClienteNombreSnapshot = table.Column<string>(type: "nvarchar(201)", maxLength: 201, nullable: false),
                    ClienteDniSnapshot = table.Column<string>(type: "nvarchar(15)", maxLength: 15, nullable: false),
                    VehiculoPatenteSnapshot = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    VehiculoDescripcionSnapshot = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    Kilometraje = table.Column<int>(type: "int", nullable: false),
                    NivelCombustible = table.Column<int>(type: "int", nullable: false),
                    EstadoExterior = table.Column<int>(type: "int", nullable: false),
                    ObservacionesEstadoExterior = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Accesorios = table.Column<int>(type: "int", nullable: false),
                    OtrosAccesorios = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    DatosVerificadosConCliente = table.Column<bool>(type: "bit", nullable: false),
                    FechaIngreso = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()"),
                    FechaEgreso = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ClienteEspera = table.Column<bool>(type: "bit", nullable: false),
                    ObservacionesRecepcion = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IngresosVehiculo", x => x.Id);
                    table.CheckConstraint("CK_IngresosVehiculo_Accesorios", "[Accesorios] >= 0 AND [Accesorios] <= 63");
                    table.CheckConstraint("CK_IngresosVehiculo_Combustible", "[NivelCombustible] IN (0, 1, 2, 3, 4)");
                    table.CheckConstraint("CK_IngresosVehiculo_EstadoExterior", "([EstadoExterior] = 0 AND [ObservacionesEstadoExterior] IS NULL) OR ([EstadoExterior] = 1 AND [ObservacionesEstadoExterior] IS NOT NULL AND LEN(LTRIM(RTRIM([ObservacionesEstadoExterior]))) > 0)");
                    table.CheckConstraint("CK_IngresosVehiculo_Fechas", "[FechaEgreso] IS NULL OR [FechaEgreso] >= [FechaIngreso]");
                    table.CheckConstraint("CK_IngresosVehiculo_Kilometraje", "[Kilometraje] >= 0");
                    table.CheckConstraint("CK_IngresosVehiculo_OtrosAccesorios", "(([Accesorios] & 32) = 0 AND [OtrosAccesorios] IS NULL) OR (([Accesorios] & 32) = 32 AND [OtrosAccesorios] IS NOT NULL AND LEN(LTRIM(RTRIM([OtrosAccesorios]))) > 0)");
                    table.CheckConstraint("CK_IngresosVehiculo_Snapshot", "LEN(LTRIM(RTRIM([ClienteNombreSnapshot]))) > 0 AND LEN(LTRIM(RTRIM([ClienteDniSnapshot]))) > 0 AND LEN(LTRIM(RTRIM([VehiculoPatenteSnapshot]))) > 0 AND LEN(LTRIM(RTRIM([VehiculoDescripcionSnapshot]))) > 0");
                    table.CheckConstraint("CK_IngresosVehiculo_Verificacion", "[DatosVerificadosConCliente] = 1");
                    table.ForeignKey(
                        name: "FK_IngresosVehiculo_Turnos_TurnoId",
                        column: x => x.TurnoId,
                        principalTable: "Turnos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IngresosVehiculo_Usuarios_RegistradoPorUsuarioId",
                        column: x => x.RegistradoPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IngresosVehiculo_Vehiculos_VehiculoId",
                        column: x => x.VehiculoId,
                        principalTable: "Vehiculos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TurnoEstados",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TurnoId = table.Column<int>(type: "int", nullable: false),
                    Estado = table.Column<int>(type: "int", nullable: false),
                    FechaCambio = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UsuarioId = table.Column<int>(type: "int", nullable: true),
                    Observaciones = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TurnoEstados", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TurnoEstados_Turnos_TurnoId",
                        column: x => x.TurnoId,
                        principalTable: "Turnos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TurnoEstados_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "OrdenesTrabajo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    IngresoVehiculoId = table.Column<int>(type: "int", nullable: false),
                    MecanicoId = table.Column<int>(type: "int", nullable: true),
                    EstadoActual = table.Column<int>(type: "int", nullable: false),
                    FechaInicio = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FechaFin = table.Column<DateTime>(type: "datetime2", nullable: true),
                    HorasEstimadas = table.Column<int>(type: "int", nullable: true),
                    HorasReales = table.Column<int>(type: "int", nullable: true),
                    CreadaPorUsuarioId = table.Column<int>(type: "int", nullable: false),
                    CostoDiagnostico = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Observaciones = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrdenesTrabajo", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrdenesTrabajo_IngresosVehiculo_IngresoVehiculoId",
                        column: x => x.IngresoVehiculoId,
                        principalTable: "IngresosVehiculo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrdenesTrabajo_Personas_MecanicoId",
                        column: x => x.MecanicoId,
                        principalTable: "Personas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrdenesTrabajo_Usuarios_CreadaPorUsuarioId",
                        column: x => x.CreadaPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Calificaciones",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrdenTrabajoId = table.Column<int>(type: "int", nullable: false),
                    ClienteId = table.Column<int>(type: "int", nullable: false),
                    Puntuacion = table.Column<int>(type: "int", nullable: false),
                    Comentario = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Fecha = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Calificaciones", x => x.Id);
                    table.CheckConstraint("CK_Calificaciones_Puntuacion", "[Puntuacion] >= 1 AND [Puntuacion] <= 5");
                    table.ForeignKey(
                        name: "FK_Calificaciones_OrdenesTrabajo_OrdenTrabajoId",
                        column: x => x.OrdenTrabajoId,
                        principalTable: "OrdenesTrabajo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Calificaciones_Personas_ClienteId",
                        column: x => x.ClienteId,
                        principalTable: "Personas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CierresOrden",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrdenTrabajoId = table.Column<int>(type: "int", nullable: false),
                    EstadoAnterior = table.Column<int>(type: "int", nullable: false),
                    EstadoResultante = table.Column<int>(type: "int", nullable: false),
                    Resultado = table.Column<int>(type: "int", nullable: false),
                    Motivo = table.Column<int>(type: "int", nullable: false),
                    Detalle = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    Fecha = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CierresOrden", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CierresOrden_OrdenesTrabajo_OrdenTrabajoId",
                        column: x => x.OrdenTrabajoId,
                        principalTable: "OrdenesTrabajo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CierresOrden_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Diagnosticos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrdenTrabajoId = table.Column<int>(type: "int", nullable: false),
                    DescripcionActual = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    FechaUltimaModificacion = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Diagnosticos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Diagnosticos_OrdenesTrabajo_OrdenTrabajoId",
                        column: x => x.OrdenTrabajoId,
                        principalTable: "OrdenesTrabajo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Evidencias",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrdenTrabajoId = table.Column<int>(type: "int", nullable: false),
                    Descripcion = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    RutaArchivo = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Fecha = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()"),
                    SubidaPorUsuarioId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Evidencias", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Evidencias_OrdenesTrabajo_OrdenTrabajoId",
                        column: x => x.OrdenTrabajoId,
                        principalTable: "OrdenesTrabajo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Evidencias_Usuarios_SubidaPorUsuarioId",
                        column: x => x.SubidaPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Garantias",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrdenTrabajoId = table.Column<int>(type: "int", nullable: false),
                    FechaInicio = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FechaFin = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Activa = table.Column<bool>(type: "bit", nullable: false),
                    CreadaPorUsuarioId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Garantias", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Garantias_OrdenesTrabajo_OrdenTrabajoId",
                        column: x => x.OrdenTrabajoId,
                        principalTable: "OrdenesTrabajo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Garantias_Usuarios_CreadaPorUsuarioId",
                        column: x => x.CreadaPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MovimientosStock",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RepuestoId = table.Column<int>(type: "int", nullable: false),
                    ProveedorRepuestoId = table.Column<int>(type: "int", nullable: true),
                    Cantidad = table.Column<int>(type: "int", nullable: false),
                    Fecha = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()"),
                    Tipo = table.Column<int>(type: "int", nullable: false),
                    RealizadoPorUsuarioId = table.Column<int>(type: "int", nullable: false),
                    OrdenTrabajoId = table.Column<int>(type: "int", nullable: true),
                    Observaciones = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MovimientosStock", x => x.Id);
                    table.CheckConstraint("CK_MovimientosStock_Cantidad", "[Cantidad] <> 0");
                    table.CheckConstraint("CK_MovimientosStock_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.CheckConstraint("CK_MovimientosStock_TipoDatos", "([Tipo] = 0 AND [Cantidad] > 0 AND [ProveedorRepuestoId] IS NOT NULL) OR ([Tipo] = 1 AND [Cantidad] < 0 AND [OrdenTrabajoId] IS NOT NULL) OR ([Tipo] = 2 AND [Cantidad] <> 0) OR ([Tipo] = 3 AND [Cantidad] > 0 AND [OrdenTrabajoId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_MovimientosStock_OrdenesTrabajo_OrdenTrabajoId",
                        column: x => x.OrdenTrabajoId,
                        principalTable: "OrdenesTrabajo",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_MovimientosStock_ProveedorRepuestos_ProveedorRepuestoId",
                        column: x => x.ProveedorRepuestoId,
                        principalTable: "ProveedorRepuestos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovimientosStock_Repuestos_RepuestoId",
                        column: x => x.RepuestoId,
                        principalTable: "Repuestos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovimientosStock_Usuarios_RealizadoPorUsuarioId",
                        column: x => x.RealizadoPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OrdenTrabajoEstados",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrdenTrabajoId = table.Column<int>(type: "int", nullable: false),
                    Estado = table.Column<int>(type: "int", nullable: false),
                    Fecha = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()"),
                    MecanicoId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrdenTrabajoEstados", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrdenTrabajoEstados_OrdenesTrabajo_OrdenTrabajoId",
                        column: x => x.OrdenTrabajoId,
                        principalTable: "OrdenesTrabajo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_OrdenTrabajoEstados_Personas_MecanicoId",
                        column: x => x.MecanicoId,
                        principalTable: "Personas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Presupuestos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrdenTrabajoId = table.Column<int>(type: "int", nullable: false),
                    MecanicoId = table.Column<int>(type: "int", nullable: true),
                    Estado = table.Column<int>(type: "int", nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    FechaUltimaModificacion = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()"),
                    MotivoRechazo = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Presupuestos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Presupuestos_OrdenesTrabajo_OrdenTrabajoId",
                        column: x => x.OrdenTrabajoId,
                        principalTable: "OrdenesTrabajo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Presupuestos_Personas_MecanicoId",
                        column: x => x.MecanicoId,
                        principalTable: "Personas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CierreOrdenMateriales",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CierreOrdenId = table.Column<int>(type: "int", nullable: false),
                    RepuestoId = table.Column<int>(type: "int", nullable: false),
                    CantidadComprometida = table.Column<int>(type: "int", nullable: false),
                    CantidadUtilizada = table.Column<int>(type: "int", nullable: false),
                    CantidadReintegrada = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CierreOrdenMateriales", x => x.Id);
                    table.CheckConstraint("CK_CierreOrdenMateriales_Cantidades", "[CantidadComprometida] >= 0 AND [CantidadUtilizada] >= 0 AND [CantidadReintegrada] >= 0 AND [CantidadUtilizada] + [CantidadReintegrada] <= [CantidadComprometida]");
                    table.ForeignKey(
                        name: "FK_CierreOrdenMateriales_CierresOrden_CierreOrdenId",
                        column: x => x.CierreOrdenId,
                        principalTable: "CierresOrden",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CierreOrdenMateriales_Repuestos_RepuestoId",
                        column: x => x.RepuestoId,
                        principalTable: "Repuestos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DiagnosticoHistoriales",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DiagnosticoId = table.Column<int>(type: "int", nullable: false),
                    Descripcion = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Fecha = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()"),
                    MecanicoId = table.Column<int>(type: "int", nullable: true),
                    RegistradoPorUsuarioId = table.Column<int>(type: "int", nullable: true),
                    TipoRegistro = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiagnosticoHistoriales", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DiagnosticoHistoriales_Diagnosticos_DiagnosticoId",
                        column: x => x.DiagnosticoId,
                        principalTable: "Diagnosticos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiagnosticoHistoriales_Personas_MecanicoId",
                        column: x => x.MecanicoId,
                        principalTable: "Personas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiagnosticoHistoriales_Usuarios_RegistradoPorUsuarioId",
                        column: x => x.RegistradoPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MovimientosStockLote",
                columns: table => new
                {
                    MovimientoStockId = table.Column<int>(type: "int", nullable: false),
                    LoteRepuestoId = table.Column<int>(type: "int", nullable: false),
                    Cantidad = table.Column<int>(type: "int", nullable: false),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MovimientosStockLote", x => new { x.MovimientoStockId, x.LoteRepuestoId });
                    table.CheckConstraint("CK_MovimientosStockLote_Cantidad", "[Cantidad] > 0");
                    table.CheckConstraint("CK_MovimientosStockLote_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.ForeignKey(
                        name: "FK_MovimientosStockLote_LotesRepuesto_LoteRepuestoId",
                        column: x => x.LoteRepuestoId,
                        principalTable: "LotesRepuesto",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovimientosStockLote_MovimientosStock_MovimientoStockId",
                        column: x => x.MovimientoStockId,
                        principalTable: "MovimientosStock",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OperacionesStockIdempotentes",
                columns: table => new
                {
                    Clave = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    TipoOperacion = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    HuellaSolicitud = table.Column<byte[]>(type: "binary(32)", nullable: false),
                    MovimientoStockId = table.Column<int>(type: "int", nullable: false),
                    MensajeResultado = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    FechaConfirmacionUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OperacionesStockIdempotentes", x => x.Clave);
                    table.CheckConstraint("CK_OperacionStock_Clave", "[Clave] <> '00000000-0000-0000-0000-000000000000'");
                    table.CheckConstraint("CK_OperacionStock_Tipo", "[TipoOperacion] IN ('Ingreso','Salida','Ajuste')");
                    table.ForeignKey(
                        name: "FK_OperacionesStockIdempotentes_MovimientosStock_MovimientoStockId",
                        column: x => x.MovimientoStockId,
                        principalTable: "MovimientosStock",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OperacionesStockIdempotentes_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PresupuestoHistoriales",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PresupuestoId = table.Column<int>(type: "int", nullable: false),
                    TotalAnterior = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Fecha = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()"),
                    Motivo = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    MecanicoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PresupuestoHistoriales", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PresupuestoHistoriales_Personas_MecanicoId",
                        column: x => x.MecanicoId,
                        principalTable: "Personas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PresupuestoHistoriales_Presupuestos_PresupuestoId",
                        column: x => x.PresupuestoId,
                        principalTable: "Presupuestos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PresupuestoItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Descripcion = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Cantidad = table.Column<int>(type: "int", nullable: false),
                    PrecioUnitario = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    RepuestoId = table.Column<int>(type: "int", nullable: true),
                    PresupuestoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PresupuestoItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PresupuestoItems_Presupuestos_PresupuestoId",
                        column: x => x.PresupuestoId,
                        principalTable: "Presupuestos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PresupuestoItems_Repuestos_RepuestoId",
                        column: x => x.RepuestoId,
                        principalTable: "Repuestos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PresupuestoVersiones",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PresupuestoId = table.Column<int>(type: "int", nullable: false),
                    NumeroVersion = table.Column<int>(type: "int", nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Decision = table.Column<int>(type: "int", nullable: false),
                    FechaEnvio = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EnviadaPorUsuarioId = table.Column<int>(type: "int", nullable: false),
                    FechaDecision = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DecididaPorUsuarioId = table.Column<int>(type: "int", nullable: true),
                    MotivoRechazo = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PresupuestoVersiones", x => x.Id);
                    table.CheckConstraint("CK_PresupuestoVersiones_NumeroVersion", "[NumeroVersion] > 0");
                    table.CheckConstraint("CK_PresupuestoVersiones_Total", "[Total] >= 0");
                    table.ForeignKey(
                        name: "FK_PresupuestoVersiones_Presupuestos_PresupuestoId",
                        column: x => x.PresupuestoId,
                        principalTable: "Presupuestos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PresupuestoVersiones_Usuarios_DecididaPorUsuarioId",
                        column: x => x.DecididaPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PresupuestoVersiones_Usuarios_EnviadaPorUsuarioId",
                        column: x => x.EnviadaPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DiagnosticoHistorialEvidencias",
                columns: table => new
                {
                    DiagnosticoHistorialId = table.Column<int>(type: "int", nullable: false),
                    EvidenciaTrabajoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiagnosticoHistorialEvidencias", x => new { x.DiagnosticoHistorialId, x.EvidenciaTrabajoId });
                    table.ForeignKey(
                        name: "FK_DiagnosticoHistorialEvidencias_DiagnosticoHistoriales_DiagnosticoHistorialId",
                        column: x => x.DiagnosticoHistorialId,
                        principalTable: "DiagnosticoHistoriales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiagnosticoHistorialEvidencias_Evidencias_EvidenciaTrabajoId",
                        column: x => x.EvidenciaTrabajoId,
                        principalTable: "Evidencias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Facturas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrdenTrabajoId = table.Column<int>(type: "int", nullable: false),
                    PresupuestoOrigenId = table.Column<int>(type: "int", nullable: true),
                    PresupuestoVersionOrigenId = table.Column<int>(type: "int", nullable: true),
                    Estado = table.Column<int>(type: "int", nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Subtotal = table.Column<decimal>(type: "decimal(18,2)", nullable: false, defaultValue: 0m),
                    TipoDescuento = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    DescuentoValor = table.Column<decimal>(type: "decimal(18,2)", nullable: false, defaultValue: 0m),
                    MontoDescuento = table.Column<decimal>(type: "decimal(18,2)", nullable: false, defaultValue: 0m),
                    FechaEmision = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()"),
                    NumeroFactura = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Observaciones = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    LinkPago = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    QRPago = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Facturas", x => x.Id);
                    table.CheckConstraint("CK_Facturas_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.ForeignKey(
                        name: "FK_Facturas_OrdenesTrabajo_OrdenTrabajoId",
                        column: x => x.OrdenTrabajoId,
                        principalTable: "OrdenesTrabajo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Facturas_PresupuestoVersiones_PresupuestoVersionOrigenId",
                        column: x => x.PresupuestoVersionOrigenId,
                        principalTable: "PresupuestoVersiones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Facturas_Presupuestos_PresupuestoOrigenId",
                        column: x => x.PresupuestoOrigenId,
                        principalTable: "Presupuestos",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PresupuestoVersionEvidencias",
                columns: table => new
                {
                    PresupuestoVersionId = table.Column<int>(type: "int", nullable: false),
                    EvidenciaTrabajoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PresupuestoVersionEvidencias", x => new { x.PresupuestoVersionId, x.EvidenciaTrabajoId });
                    table.ForeignKey(
                        name: "FK_PresupuestoVersionEvidencias_Evidencias_EvidenciaTrabajoId",
                        column: x => x.EvidenciaTrabajoId,
                        principalTable: "Evidencias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PresupuestoVersionEvidencias_PresupuestoVersiones_PresupuestoVersionId",
                        column: x => x.PresupuestoVersionId,
                        principalTable: "PresupuestoVersiones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PresupuestoVersionItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PresupuestoVersionId = table.Column<int>(type: "int", nullable: false),
                    Descripcion = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Cantidad = table.Column<int>(type: "int", nullable: false),
                    PrecioUnitario = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    RepuestoId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PresupuestoVersionItems", x => x.Id);
                    table.CheckConstraint("CK_PresupuestoVersionItems_Cantidad", "[Cantidad] > 0");
                    table.CheckConstraint("CK_PresupuestoVersionItems_PrecioUnitario", "[PrecioUnitario] >= 0");
                    table.ForeignKey(
                        name: "FK_PresupuestoVersionItems_PresupuestoVersiones_PresupuestoVersionId",
                        column: x => x.PresupuestoVersionId,
                        principalTable: "PresupuestoVersiones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PresupuestoVersionItems_Repuestos_RepuestoId",
                        column: x => x.RepuestoId,
                        principalTable: "Repuestos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FacturaItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Descripcion = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Cantidad = table.Column<int>(type: "int", nullable: false),
                    PrecioUnitario = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    FacturaId = table.Column<int>(type: "int", nullable: false),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FacturaItems", x => x.Id);
                    table.CheckConstraint("CK_FacturaItems_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.ForeignKey(
                        name: "FK_FacturaItems_Facturas_FacturaId",
                        column: x => x.FacturaId,
                        principalTable: "Facturas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Pagos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FacturaId = table.Column<int>(type: "int", nullable: false),
                    Monto = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    PagaCon = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Cambio = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    FechaPago = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()"),
                    MetodoPago = table.Column<int>(type: "int", nullable: false),
                    Estado = table.Column<int>(type: "int", nullable: false),
                    RegistradoPorUsuarioId = table.Column<int>(type: "int", nullable: false),
                    DVH = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pagos", x => x.Id);
                    table.CheckConstraint("CK_Pagos_DVH", "[DVH] IS NULL OR (DATALENGTH([DVH]) = 64 AND [DVH] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%')");
                    table.ForeignKey(
                        name: "FK_Pagos_Facturas_FacturaId",
                        column: x => x.FacturaId,
                        principalTable: "Facturas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Pagos_Usuarios_RegistradoPorUsuarioId",
                        column: x => x.RegistradoPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CierreOrdenItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CierreOrdenId = table.Column<int>(type: "int", nullable: false),
                    PresupuestoVersionItemId = table.Column<int>(type: "int", nullable: false),
                    CantidadRealizada = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CierreOrdenItems", x => x.Id);
                    table.CheckConstraint("CK_CierreOrdenItems_Cantidad", "[CantidadRealizada] >= 0");
                    table.ForeignKey(
                        name: "FK_CierreOrdenItems_CierresOrden_CierreOrdenId",
                        column: x => x.CierreOrdenId,
                        principalTable: "CierresOrden",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CierreOrdenItems_PresupuestoVersionItems_PresupuestoVersionItemId",
                        column: x => x.PresupuestoVersionItemId,
                        principalTable: "PresupuestoVersionItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "GarantiaItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GarantiaId = table.Column<int>(type: "int", nullable: false),
                    FacturaItemId = table.Column<int>(type: "int", nullable: false),
                    MesesGarantia = table.Column<int>(type: "int", nullable: false),
                    Observaciones = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GarantiaItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GarantiaItems_FacturaItems_FacturaItemId",
                        column: x => x.FacturaItemId,
                        principalTable: "FacturaItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GarantiaItems_Garantias_GarantiaId",
                        column: x => x.GarantiaId,
                        principalTable: "Garantias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "ConfiguracionRecepcion",
                columns: new[] { "Id", "CupoDiario", "ToleranciaMinutos", "ZonaHoraria" },
                values: new object[] { 1, 24, 30, "Argentina Standard Time" });

            migrationBuilder.CreateIndex(
                name: "IX_Auditorias_Accion_FechaUtc_Id",
                table: "Auditorias",
                columns: new[] { "Accion", "FechaUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Auditorias_Fecha",
                table: "Auditorias",
                column: "Fecha");

            migrationBuilder.CreateIndex(
                name: "IX_Auditorias_SesionAuditoriaId_FechaUtc_Id",
                table: "Auditorias",
                columns: new[] { "SesionAuditoriaId", "FechaUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Auditorias_SesionAuditoriaId_UsuarioId",
                table: "Auditorias",
                columns: new[] { "SesionAuditoriaId", "UsuarioId" });

            migrationBuilder.CreateIndex(
                name: "IX_Auditorias_UsuarioId",
                table: "Auditorias",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_AutorregistrosCliente_EmailNormalizado",
                table: "AutorregistrosCliente",
                column: "EmailNormalizado",
                unique: true,
                filter: "[FechaCierre] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AutorregistrosCliente_FechaCierre_FechaVencimiento",
                table: "AutorregistrosCliente",
                columns: new[] { "FechaCierre", "FechaVencimiento" });

            migrationBuilder.CreateIndex(
                name: "IX_AutorregistrosCliente_PersonaId",
                table: "AutorregistrosCliente",
                column: "PersonaId",
                unique: true,
                filter: "[FechaCierre] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Calificaciones_ClienteId",
                table: "Calificaciones",
                column: "ClienteId");

            migrationBuilder.CreateIndex(
                name: "IX_Calificaciones_OrdenTrabajoId",
                table: "Calificaciones",
                column: "OrdenTrabajoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CambiosEmailCliente_TokenHash",
                table: "CambiosEmailCliente",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CierreOrdenItems_CierreOrdenId_PresupuestoVersionItemId",
                table: "CierreOrdenItems",
                columns: new[] { "CierreOrdenId", "PresupuestoVersionItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CierreOrdenItems_PresupuestoVersionItemId",
                table: "CierreOrdenItems",
                column: "PresupuestoVersionItemId");

            migrationBuilder.CreateIndex(
                name: "IX_CierreOrdenMateriales_CierreOrdenId_RepuestoId",
                table: "CierreOrdenMateriales",
                columns: new[] { "CierreOrdenId", "RepuestoId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CierreOrdenMateriales_RepuestoId",
                table: "CierreOrdenMateriales",
                column: "RepuestoId");

            migrationBuilder.CreateIndex(
                name: "IX_CierresOrden_OrdenTrabajoId",
                table: "CierresOrden",
                column: "OrdenTrabajoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CierresOrden_UsuarioId",
                table: "CierresOrden",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticoHistoriales_DiagnosticoId",
                table: "DiagnosticoHistoriales",
                column: "DiagnosticoId");

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticoHistoriales_MecanicoId",
                table: "DiagnosticoHistoriales",
                column: "MecanicoId");

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticoHistoriales_RegistradoPorUsuarioId",
                table: "DiagnosticoHistoriales",
                column: "RegistradoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_DiagnosticoHistorialEvidencias_EvidenciaTrabajoId",
                table: "DiagnosticoHistorialEvidencias",
                column: "EvidenciaTrabajoId");

            migrationBuilder.CreateIndex(
                name: "IX_Diagnosticos_OrdenTrabajoId",
                table: "Diagnosticos",
                column: "OrdenTrabajoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DominiosVehiculares_PersonaId",
                table: "DominiosVehiculares",
                column: "PersonaId");

            migrationBuilder.CreateIndex(
                name: "IX_DominiosVehiculares_VehiculoId",
                table: "DominiosVehiculares",
                column: "VehiculoId",
                unique: true,
                filter: "[FechaHasta] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EnlacesPasswordCliente_TokenHash",
                table: "EnlacesPasswordCliente",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Evidencias_OrdenTrabajoId",
                table: "Evidencias",
                column: "OrdenTrabajoId");

            migrationBuilder.CreateIndex(
                name: "IX_Evidencias_SubidaPorUsuarioId",
                table: "Evidencias",
                column: "SubidaPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_FacturaItems_FacturaId",
                table: "FacturaItems",
                column: "FacturaId");

            migrationBuilder.CreateIndex(
                name: "IX_Facturas_NumeroFactura",
                table: "Facturas",
                column: "NumeroFactura",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Facturas_OrdenTrabajoId",
                table: "Facturas",
                column: "OrdenTrabajoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Facturas_PresupuestoOrigenId",
                table: "Facturas",
                column: "PresupuestoOrigenId");

            migrationBuilder.CreateIndex(
                name: "IX_Facturas_PresupuestoVersionOrigenId",
                table: "Facturas",
                column: "PresupuestoVersionOrigenId");

            migrationBuilder.CreateIndex(
                name: "IX_FamiliaPatentes_PatenteId",
                table: "FamiliaPatentes",
                column: "PatenteId");

            migrationBuilder.CreateIndex(
                name: "IX_Familias_FamiliaPadreId",
                table: "Familias",
                column: "FamiliaPadreId");

            migrationBuilder.CreateIndex(
                name: "IX_Familias_Nombre",
                table: "Familias",
                column: "Nombre",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GarantiaItems_FacturaItemId",
                table: "GarantiaItems",
                column: "FacturaItemId");

            migrationBuilder.CreateIndex(
                name: "IX_GarantiaItems_GarantiaId",
                table: "GarantiaItems",
                column: "GarantiaId");

            migrationBuilder.CreateIndex(
                name: "IX_Garantias_CreadaPorUsuarioId",
                table: "Garantias",
                column: "CreadaPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_Garantias_OrdenTrabajoId",
                table: "Garantias",
                column: "OrdenTrabajoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IngresosVehiculo_RegistradoPorUsuarioId",
                table: "IngresosVehiculo",
                column: "RegistradoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_IngresosVehiculo_TurnoId",
                table: "IngresosVehiculo",
                column: "TurnoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IngresosVehiculo_VehiculoId",
                table: "IngresosVehiculo",
                column: "VehiculoId",
                unique: true,
                filter: "[FechaEgreso] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_InvitacionesCliente_EmitidaPorUsuarioId",
                table: "InvitacionesCliente",
                column: "EmitidaPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_InvitacionesCliente_PersonaId_FechaConsumida_FechaInvalidacion",
                table: "InvitacionesCliente",
                columns: new[] { "PersonaId", "FechaConsumida", "FechaInvalidacion" });

            migrationBuilder.CreateIndex(
                name: "IX_InvitacionesCliente_TokenHash",
                table: "InvitacionesCliente",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LotesRepuesto_CodigoLote",
                table: "LotesRepuesto",
                column: "CodigoLote",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LotesRepuesto_ProveedorRepuestoId_RepuestoId",
                table: "LotesRepuesto",
                columns: new[] { "ProveedorRepuestoId", "RepuestoId" });

            migrationBuilder.CreateIndex(
                name: "IX_LotesRepuesto_RepuestoId_FechaIngreso_Id",
                table: "LotesRepuesto",
                columns: new[] { "RepuestoId", "FechaIngreso", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Marcas_Nombre",
                table: "Marcas",
                column: "Nombre",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Modelos_MarcaId_Nombre",
                table: "Modelos",
                columns: new[] { "MarcaId", "Nombre" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosStock_OrdenTrabajoId",
                table: "MovimientosStock",
                column: "OrdenTrabajoId");

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosStock_ProveedorRepuestoId",
                table: "MovimientosStock",
                column: "ProveedorRepuestoId");

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosStock_RealizadoPorUsuarioId",
                table: "MovimientosStock",
                column: "RealizadoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosStock_RepuestoId",
                table: "MovimientosStock",
                column: "RepuestoId");

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosStockLote_LoteRepuestoId",
                table: "MovimientosStockLote",
                column: "LoteRepuestoId");

            migrationBuilder.CreateIndex(
                name: "IX_Notificaciones_PersonaId",
                table: "Notificaciones",
                column: "PersonaId");

            migrationBuilder.CreateIndex(
                name: "IX_OperacionesStockIdempotentes_MovimientoStockId",
                table: "OperacionesStockIdempotentes",
                column: "MovimientoStockId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OperacionesStockIdempotentes_UsuarioId",
                table: "OperacionesStockIdempotentes",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_OrdenCompraItems_OrdenCompraId",
                table: "OrdenCompraItems",
                column: "OrdenCompraId");

            migrationBuilder.CreateIndex(
                name: "IX_OrdenCompraItems_RepuestoId",
                table: "OrdenCompraItems",
                column: "RepuestoId");

            migrationBuilder.CreateIndex(
                name: "IX_OrdenesCompra_ProveedorId",
                table: "OrdenesCompra",
                column: "ProveedorId");

            migrationBuilder.CreateIndex(
                name: "IX_OrdenesCompra_RegistradaPorUsuarioId",
                table: "OrdenesCompra",
                column: "RegistradaPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_OrdenesTrabajo_CreadaPorUsuarioId",
                table: "OrdenesTrabajo",
                column: "CreadaPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_OrdenesTrabajo_IngresoVehiculoId",
                table: "OrdenesTrabajo",
                column: "IngresoVehiculoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrdenesTrabajo_MecanicoId",
                table: "OrdenesTrabajo",
                column: "MecanicoId");

            migrationBuilder.CreateIndex(
                name: "IX_OrdenTrabajoEstados_MecanicoId",
                table: "OrdenTrabajoEstados",
                column: "MecanicoId");

            migrationBuilder.CreateIndex(
                name: "IX_OrdenTrabajoEstados_OrdenTrabajoId",
                table: "OrdenTrabajoEstados",
                column: "OrdenTrabajoId");

            migrationBuilder.CreateIndex(
                name: "IX_Pagos_FacturaId",
                table: "Pagos",
                column: "FacturaId");

            migrationBuilder.CreateIndex(
                name: "IX_Pagos_RegistradoPorUsuarioId",
                table: "Pagos",
                column: "RegistradoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_Patentes_Nombre",
                table: "Patentes",
                column: "Nombre",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PersonaPatentes_OtorgadoPorUsuarioId",
                table: "PersonaPatentes",
                column: "OtorgadoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_PersonaPatentes_PatenteId",
                table: "PersonaPatentes",
                column: "PatenteId");

            migrationBuilder.CreateIndex(
                name: "IX_PersonaRoles_OtorgadoPorUsuarioId",
                table: "PersonaRoles",
                column: "OtorgadoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_PersonaRoles_RolId",
                table: "PersonaRoles",
                column: "RolId");

            migrationBuilder.CreateIndex(
                name: "IX_Personas_Dni",
                table: "Personas",
                column: "Dni",
                unique: true,
                filter: "[Dni] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PresupuestoHistoriales_MecanicoId",
                table: "PresupuestoHistoriales",
                column: "MecanicoId");

            migrationBuilder.CreateIndex(
                name: "IX_PresupuestoHistoriales_PresupuestoId",
                table: "PresupuestoHistoriales",
                column: "PresupuestoId");

            migrationBuilder.CreateIndex(
                name: "IX_PresupuestoItems_PresupuestoId",
                table: "PresupuestoItems",
                column: "PresupuestoId");

            migrationBuilder.CreateIndex(
                name: "IX_PresupuestoItems_RepuestoId",
                table: "PresupuestoItems",
                column: "RepuestoId");

            migrationBuilder.CreateIndex(
                name: "IX_Presupuestos_MecanicoId",
                table: "Presupuestos",
                column: "MecanicoId");

            migrationBuilder.CreateIndex(
                name: "IX_Presupuestos_OrdenTrabajoId",
                table: "Presupuestos",
                column: "OrdenTrabajoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PresupuestoVersiones_DecididaPorUsuarioId",
                table: "PresupuestoVersiones",
                column: "DecididaPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_PresupuestoVersiones_EnviadaPorUsuarioId",
                table: "PresupuestoVersiones",
                column: "EnviadaPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_PresupuestoVersiones_PresupuestoId_NumeroVersion",
                table: "PresupuestoVersiones",
                columns: new[] { "PresupuestoId", "NumeroVersion" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PresupuestoVersionEvidencias_EvidenciaTrabajoId",
                table: "PresupuestoVersionEvidencias",
                column: "EvidenciaTrabajoId");

            migrationBuilder.CreateIndex(
                name: "IX_PresupuestoVersionItems_PresupuestoVersionId",
                table: "PresupuestoVersionItems",
                column: "PresupuestoVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_PresupuestoVersionItems_RepuestoId",
                table: "PresupuestoVersionItems",
                column: "RepuestoId");

            migrationBuilder.CreateIndex(
                name: "IX_ProveedorRepuestos_ProveedorId_RepuestoId",
                table: "ProveedorRepuestos",
                columns: new[] { "ProveedorId", "RepuestoId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProveedorRepuestos_RepuestoId",
                table: "ProveedorRepuestos",
                column: "RepuestoId",
                unique: true,
                filter: "[Principal] = 1 AND [Activo] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_RepuestoModeloCompatible_ModeloId",
                table: "RepuestoModeloCompatible",
                column: "ModeloId");

            migrationBuilder.CreateIndex(
                name: "IX_Repuestos_CategoriaId",
                table: "Repuestos",
                column: "CategoriaId");

            migrationBuilder.CreateIndex(
                name: "IX_Repuestos_SKU",
                table: "Repuestos",
                column: "SKU",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Roles_Nombre",
                table: "Roles",
                column: "Nombre",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RolFamilias_FamiliaId",
                table: "RolFamilias",
                column: "FamiliaId");

            migrationBuilder.CreateIndex(
                name: "IX_SesionesAuditoria_UsuarioId_InicioUtc",
                table: "SesionesAuditoria",
                columns: new[] { "UsuarioId", "InicioUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_TurnoEstados_TurnoId",
                table: "TurnoEstados",
                column: "TurnoId");

            migrationBuilder.CreateIndex(
                name: "IX_TurnoEstados_UsuarioId",
                table: "TurnoEstados",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_Turnos_ClienteId",
                table: "Turnos",
                column: "ClienteId");

            migrationBuilder.CreateIndex(
                name: "IX_Turnos_CreadoPorUsuarioId",
                table: "Turnos",
                column: "CreadoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_Turnos_FechaInicio_Estado",
                table: "Turnos",
                columns: new[] { "FechaInicio", "Estado" });

            migrationBuilder.CreateIndex(
                name: "IX_Turnos_VehiculoId",
                table: "Turnos",
                column: "VehiculoId");

            migrationBuilder.CreateIndex(
                name: "IX_Usuarios_EmailLogin",
                table: "Usuarios",
                column: "EmailLogin",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Usuarios_PersonaId",
                table: "Usuarios",
                column: "PersonaId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Usuarios_Username",
                table: "Usuarios",
                column: "Username",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vehiculos_MarcaId",
                table: "Vehiculos",
                column: "MarcaId");

            migrationBuilder.CreateIndex(
                name: "IX_Vehiculos_ModeloId",
                table: "Vehiculos",
                column: "ModeloId");

            migrationBuilder.CreateIndex(
                name: "IX_Vehiculos_Patente",
                table: "Vehiculos",
                column: "Patente",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vehiculos_Vin",
                table: "Vehiculos",
                column: "Vin",
                unique: true,
                filter: "[Vin] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Guarda de reversión: esta migración crea el esquema completo. Revertirla elimina todas las tablas,
            // por lo que se rechaza si la base contiene líneas base DVV o cuentas (instalación con datos).
            // Para volver atrás, restaurar un respaldo verificado o recrear una base descartable.
            migrationBuilder.Sql(@"
IF OBJECT_ID(N'[DigitosVerificadoresVerticales]', N'U') IS NOT NULL AND EXISTS (SELECT 1 FROM [DigitosVerificadoresVerticales])
    THROW 51001, 'Reversion rechazada: existen lineas base DVV. Restaurar un respaldo verificado mediante un procedimiento autorizado.', 1;
IF OBJECT_ID(N'[Usuarios]', N'U') IS NOT NULL AND EXISTS (SELECT 1 FROM [Usuarios])
    THROW 51002, 'Reversion rechazada: la base contiene cuentas de usuario. Esta migracion elimina todo el esquema.', 1;
");

            migrationBuilder.DropTable(
                name: "Auditorias");

            migrationBuilder.DropTable(
                name: "AutorregistrosCliente");

            migrationBuilder.DropTable(
                name: "Calificaciones");

            migrationBuilder.DropTable(
                name: "CambiosEmailCliente");

            migrationBuilder.DropTable(
                name: "CierreOrdenItems");

            migrationBuilder.DropTable(
                name: "CierreOrdenMateriales");

            migrationBuilder.DropTable(
                name: "ConfiguracionNegocio");

            migrationBuilder.DropTable(
                name: "ConfiguracionRecepcion");

            migrationBuilder.DropTable(
                name: "CuposRecepcionFecha");

            migrationBuilder.DropTable(
                name: "DiagnosticoHistorialEvidencias");

            migrationBuilder.DropTable(
                name: "DigitosVerificadoresVerticales");

            migrationBuilder.DropTable(
                name: "DominiosVehiculares");

            migrationBuilder.DropTable(
                name: "EnlacesPasswordCliente");

            migrationBuilder.DropTable(
                name: "FamiliaPatentes");

            migrationBuilder.DropTable(
                name: "GarantiaItems");

            migrationBuilder.DropTable(
                name: "IntentosAcceso");

            migrationBuilder.DropTable(
                name: "InvitacionesCliente");

            migrationBuilder.DropTable(
                name: "MovimientosStockLote");

            migrationBuilder.DropTable(
                name: "Notificaciones");

            migrationBuilder.DropTable(
                name: "OperacionesStockIdempotentes");

            migrationBuilder.DropTable(
                name: "OrdenCompraItems");

            migrationBuilder.DropTable(
                name: "OrdenTrabajoEstados");

            migrationBuilder.DropTable(
                name: "Pagos");

            migrationBuilder.DropTable(
                name: "PersonaPatentes");

            migrationBuilder.DropTable(
                name: "PersonaRoles");

            migrationBuilder.DropTable(
                name: "PresupuestoHistoriales");

            migrationBuilder.DropTable(
                name: "PresupuestoItems");

            migrationBuilder.DropTable(
                name: "PresupuestoVersionEvidencias");

            migrationBuilder.DropTable(
                name: "RepuestoModeloCompatible");

            migrationBuilder.DropTable(
                name: "RolFamilias");

            migrationBuilder.DropTable(
                name: "TurnoEstados");

            migrationBuilder.DropTable(
                name: "SesionesAuditoria");

            migrationBuilder.DropTable(
                name: "PresupuestoVersionItems");

            migrationBuilder.DropTable(
                name: "CierresOrden");

            migrationBuilder.DropTable(
                name: "DiagnosticoHistoriales");

            migrationBuilder.DropTable(
                name: "FacturaItems");

            migrationBuilder.DropTable(
                name: "Garantias");

            migrationBuilder.DropTable(
                name: "LotesRepuesto");

            migrationBuilder.DropTable(
                name: "MovimientosStock");

            migrationBuilder.DropTable(
                name: "OrdenesCompra");

            migrationBuilder.DropTable(
                name: "Patentes");

            migrationBuilder.DropTable(
                name: "Evidencias");

            migrationBuilder.DropTable(
                name: "Familias");

            migrationBuilder.DropTable(
                name: "Roles");

            migrationBuilder.DropTable(
                name: "Diagnosticos");

            migrationBuilder.DropTable(
                name: "Facturas");

            migrationBuilder.DropTable(
                name: "ProveedorRepuestos");

            migrationBuilder.DropTable(
                name: "PresupuestoVersiones");

            migrationBuilder.DropTable(
                name: "Proveedores");

            migrationBuilder.DropTable(
                name: "Repuestos");

            migrationBuilder.DropTable(
                name: "Presupuestos");

            migrationBuilder.DropTable(
                name: "Categorias");

            migrationBuilder.DropTable(
                name: "OrdenesTrabajo");

            migrationBuilder.DropTable(
                name: "IngresosVehiculo");

            migrationBuilder.DropTable(
                name: "Turnos");

            migrationBuilder.DropTable(
                name: "Usuarios");

            migrationBuilder.DropTable(
                name: "Vehiculos");

            migrationBuilder.DropTable(
                name: "Personas");

            migrationBuilder.DropTable(
                name: "Modelos");

            migrationBuilder.DropTable(
                name: "Marcas");
        }
    }
}

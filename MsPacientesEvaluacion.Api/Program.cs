using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using MsPacientesEvaluacion.Api.Middleware;
using MsPacientesEvaluacion.Api.Salud;
using MsPacientesEvaluacion.Api.ServiceDiscovery;
using MsPacientesEvaluacion.Application.Commands.RegistrarPaciente;
using MsPacientesEvaluacion.Infrastructure;
using MsPacientesEvaluacion.Infrastructure.Messaging;
using MsPacientesEvaluacion.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// S9 (A2): los command handlers viven en Application y los query handlers en Infrastructure;
// MediatR escanea los dos ensamblados.
builder.Services.AddMediatR(cfg => cfg.RegisterServicesFromAssemblies(
    typeof(RegistrarPacienteCommandHandler).Assembly,
    typeof(PacientesDbContext).Assembly));

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddControllers();

// S19 (D2): un cuerpo, query o valor de ruta que no se puede leer responde 400
// {codigo, mensaje}, no un ProblemDetails.
builder.Services.Configure<Microsoft.AspNetCore.Mvc.ApiBehaviorOptions>(options =>
{
    // Los 4xx sin cuerpo (404, 415...) los escribe UseStatusCodePages, no un ProblemDetails.
    options.SuppressMapClientErrors = true;
    options.InvalidModelStateResponseFactory = context =>
    {
        var campo = context.ModelState
            .Where(e => e.Value?.Errors.Count > 0)
            .Select(e => e.Key)
            .FirstOrDefault();
        var mensaje = string.IsNullOrEmpty(campo)
            ? "La solicitud no es válida."
            : $"El campo '{campo}' no tiene un valor válido.";
        return new Microsoft.AspNetCore.Mvc.BadRequestObjectResult(new { codigo = "SOLICITUD_INVALIDA", mensaje });
    };
});
builder.Services.AddEndpointsApiExplorer();

// --- Seguridad: JWT ---------------------------------------------------
// El token lo emite el API Gateway (POST /auth/login). Este servicio lo vuelve a validar con
// el mismo secreto/issuer/audience, para que nadie pueda saltarse el Gateway llamando directo
// a este puerto. El rol viaja en el claim "rol" (admin, nutricionista, paciente, cocina, repartidor).
var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtSecret = jwtSection["Secret"]
    ?? throw new InvalidOperationException("Falta configurar Jwt:Secret (variable de entorno Jwt__Secret).");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSection["Issuer"],
            ValidAudience = jwtSection["Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
            RoleClaimType = "rol",
            NameClaimType = "name",
            ClockSkew = TimeSpan.FromSeconds(30),
        };
        // S19: 401 y 403 también responden {codigo, mensaje}.
        options.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                await RespuestasDeError.EscribirAsync(context.Response, StatusCodes.Status401Unauthorized,
                    "NO_AUTENTICADO", "Se requiere un token válido emitido por el API Gateway.");
            },
            OnForbidden = context => RespuestasDeError.EscribirAsync(context.Response, StatusCodes.Status403Forbidden,
                "ACCESO_DENEGADO", "El rol del usuario no permite esta operación."),
        };
    });

// S7 (S3): todo endpoint sin [Authorize]/[AllowAnonymous] exige un usuario autenticado,
// para que un endpoint nuevo nunca quede abierto por olvido.
builder.Services.AddAuthorization(options =>
    options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build());

// --- Service Discovery: Consul -----------------------------------------
// Esta instancia se anuncia sola en Consul al arrancar (nombre, dirección, puerto) y se
// da de baja al apagarse. Consul además le hace health check a GET /health cada 10s.
builder.Services.RegisterServiceToServiceDiscovery(builder.Configuration);

// S8 (H2): /health comprueba la base (SELECT a través del DbContext) y el broker.
builder.Services.AddHealthChecks()
    .AddDbContextCheck<PacientesDbContext>("base-de-datos")
    .AddCheck<RabbitMqHealthCheck>("rabbitmq", timeout: TimeSpan.FromSeconds(3));

builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Autenticación JWT. Pega: Bearer {token obtenido en POST /auth/login del API Gateway}",
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" },
            },
            Array.Empty<string>()
        },
    });
});

var app = builder.Build();

// Aplicar migraciones automáticamente al arrancar (igual que MsProduccionAlimentos.Api).
// Database:MigrarAlArrancar=false solo lo usan los tests que simulan la base caída.
if (app.Configuration.GetValue("Database:MigrarAlArrancar", true))
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<PacientesDbContext>().Database.Migrate();
}

// Primero del pipeline: traduce cualquier fallo de abajo a {codigo, mensaje} una sola vez (S19).
app.UseMiddleware<ExceptionHandlingMiddleware>();

// S19: los errores del framework sin cuerpo (ruta inexistente, método no permitido,
// tipo de contenido no soportado) también responden {codigo, mensaje}.
app.UseStatusCodePages(async context =>
{
    var response = context.HttpContext.Response;
    var (codigo, mensaje) = response.StatusCode switch
    {
        StatusCodes.Status404NotFound => ("RECURSO_NO_ENCONTRADO", "El recurso solicitado no existe."),
        StatusCodes.Status405MethodNotAllowed => ("METODO_NO_PERMITIDO", "El método HTTP no está permitido en este recurso."),
        StatusCodes.Status415UnsupportedMediaType => ("SOLICITUD_INVALIDA", "El tipo de contenido de la solicitud no es válido."),
        StatusCodes.Status401Unauthorized => ("NO_AUTENTICADO", "Se requiere un token válido emitido por el API Gateway."),
        StatusCodes.Status403Forbidden => ("ACCESO_DENEGADO", "El rol del usuario no permite esta operación."),
        _ => ("SOLICITUD_INVALIDA", "La solicitud no es válida."),
    };
    await RespuestasDeError.EscribirAsync(response, response.StatusCode, codigo, mensaje);
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

// Lo consulta Consul (Service Discovery) para saber si esta instancia sigue viva.
// Queda público a propósito: Consul le pega directo, sin token. 503 si la base o el broker fallan.
app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    ResponseWriter = RespuestaSalud.EscribirAsync,
}).AllowAnonymous();

app.MapControllers();
app.Run();

public partial class Program { }

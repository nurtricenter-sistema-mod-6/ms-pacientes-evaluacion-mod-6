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

// A2: los command handlers viven en Application y los query handlers en Infrastructure;
// MediatR escanea los dos ensamblados.
builder.Services.AddMediatR(cfg => cfg.RegisterServicesFromAssemblies(
    typeof(RegistrarPacienteCommandHandler).Assembly,
    typeof(PacientesDbContext).Assembly));

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddControllers();

// D2: un cuerpo, query o valor de ruta que no se puede leer responde 400
// {codigo, mensaje}, no un ProblemDetails.
builder.Services.Configure<Microsoft.AspNetCore.Mvc.ApiBehaviorOptions>(options =>
{
    // Los 4xx sin cuerpo (404, 415...) los escribe UseStatusCodePages, no un ProblemDetails.
    options.SuppressMapClientErrors = true;
    // D2.1: un Guid mal formado en la ruta o la query es ID_INVALIDO con el nombre del parámetro.
    options.InvalidModelStateResponseFactory = context =>
    {
        var claves = context.ModelState.Where(e => e.Value?.Errors.Count > 0).Select(e => e.Key).ToList();
        var idMalFormado = claves.FirstOrDefault(clave => context.ActionDescriptor.Parameters
            .Any(p => p.Name == clave && (p.ParameterType == typeof(Guid) || p.ParameterType == typeof(Guid?))));
        if (idMalFormado is not null)
            return RespuestasDeError.ComoResultado(ErroresGenericos.IdInvalido(idMalFormado));

        // El lector JSON informa el campo como "$.campo"; se prefiere a la clave del parámetro.
        // D2.1: un campo requerido que falta llega con el nombre de la propiedad C#
        // ("Apellido"); el mensaje usa el nombre JSON en camelCase, segmento por segmento.
        var campo = claves.FirstOrDefault(c => c.StartsWith("$.", StringComparison.Ordinal))?[2..]
            ?? ComoCamelCase(claves.FirstOrDefault(c => c != "$" && !c.StartsWith('$')));
        return RespuestasDeError.ComoResultado(string.IsNullOrEmpty(campo)
            ? ErroresGenericos.SolicitudInvalida
            : ErroresGenericos.CampoInvalido(campo));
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

// S6: la cadena de conexión lleva la contraseña de la base y no se versiona (ConnectionStrings__PacientesConnection, del .env).
if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("PacientesConnection")))
    throw new InvalidOperationException("Falta configurar ConnectionStrings:PacientesConnection (variable de entorno ConnectionStrings__PacientesConnection).");

// S6: las credenciales del broker salen del .env (RabbitMq__UserName / RabbitMq__Password), sin valor
// por defecto. Con RabbitMq:Habilitado=false (tests, sin broker) no se exigen.
if (builder.Configuration.GetValue("RabbitMq:Habilitado", true))
{
    foreach (var clave in new[] { "RabbitMq:UserName", "RabbitMq:Password" })
        if (string.IsNullOrWhiteSpace(builder.Configuration[clave]))
            throw new InvalidOperationException($"Falta configurar {clave} (variable de entorno {clave.Replace(":", "__")}).");
}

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
        // D2.1: 401 y 403 también responden {codigo, mensaje}.
        options.Events = new JwtBearerEvents
        {
            // S8: un token con más de un rol no tiene ninguno,
            // así todo endpoint con roles responde 403, igual que el gateway.
            OnTokenValidated = context =>
            {
                if (context.Principal?.Identity is System.Security.Claims.ClaimsIdentity identidad)
                {
                    var roles = identidad.FindAll("rol").ToList();
                    if (roles.Count > 1)
                        roles.ForEach(identidad.RemoveClaim);
                }
                return Task.CompletedTask;
            },
            OnChallenge = async context =>
            {
                context.HandleResponse();
                await RespuestasDeError.EscribirAsync(context.Response, ErroresGenericos.NoAutenticado);
            },
            OnForbidden = context => RespuestasDeError.EscribirAsync(context.Response, ErroresGenericos.AccesoDenegado),
        };
    });

// S8: todo endpoint sin [Authorize]/[AllowAnonymous] exige un usuario autenticado,
// para que un endpoint nuevo nunca quede abierto por olvido.
builder.Services.AddAuthorization(options =>
    options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build());

// --- Service Discovery: Consul -----------------------------------------
// Esta instancia se anuncia sola en Consul al arrancar (nombre, dirección, puerto) y se
// da de baja al apagarse. Consul además le hace health check a GET /health cada 10s.
builder.Services.RegisterServiceToServiceDiscovery(builder.Configuration);

// H2: /health comprueba la base (SELECT a través del DbContext) y el broker.
builder.Services.AddHealthChecks()
    .AddDbContextCheck<PacientesDbContext>(RespuestaSalud.BaseDeDatos)
    .AddCheck<RabbitMqHealthCheck>(RespuestaSalud.Broker, timeout: TimeSpan.FromSeconds(3));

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

// Aplica las migraciones al arrancar.
// Database:MigrarAlArrancar=false solo lo usan los tests que simulan la base caída.
if (app.Configuration.GetValue("Database:MigrarAlArrancar", true))
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<PacientesDbContext>().Database.Migrate();
}

// H3: primero del pipeline, así toda respuesta (también los errores) lleva X-Correlation-Id.
app.UseMiddleware<CorrelacionMiddleware>();

// Traduce cualquier fallo de abajo a {codigo, mensaje} una sola vez (D2).
app.UseMiddleware<ExceptionHandlingMiddleware>();

// D2.1: los errores del framework sin cuerpo (ruta inexistente, método no permitido,
// tipo de contenido no soportado) también responden {codigo, mensaje}.
app.UseStatusCodePages(async context =>
{
    var response = context.HttpContext.Response;
    await RespuestasDeError.EscribirAsync(response, ErroresGenericos.PorStatus(response.StatusCode));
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

public partial class Program
{
    private static string? ComoCamelCase(string? clave) => clave is null
        ? null
        : string.Join('.', clave.Split('.').Select(System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName));
}

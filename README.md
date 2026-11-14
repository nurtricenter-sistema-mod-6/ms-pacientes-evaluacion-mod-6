# MsPacientesEvaluacion.Api

Microservicio de Pacientes y Evaluación Nutricional — parte del proyecto **NurTricenter** (Diplomado de Arquitectura de Microservicios).

Responsable de: registro de pacientes, consultas iniciales, evaluaciones de seguimiento, asignación de nutricionista, y publicación del evento `PacienteRegistrado` (vía RabbitMQ, con patrón Transactional Outbox) para que lo consuma el microservicio de Producción.

## Tecnología

.NET 8, ASP.NET Core (Minimal Hosting), MediatR (CQRS), Entity Framework Core, JWT (autenticación/autorización por roles), RabbitMQ (mensajería), Consul (Service Discovery).

## Cómo correrlo con Docker

```
docker build -t ms-pacientes-evaluacion .
docker run -p 5144:8080 ms-pacientes-evaluacion
```

Requiere variables de entorno para conectarse a SQL Server, RabbitMQ y Consul — ver `appsettings.json` para los nombres de configuración esperados (`ConnectionStrings:PacientesConnection`, `RabbitMq:*`, `ServiceDiscovery:*`, `Jwt:*`).

## Usuarios de prueba

El servicio no emite tokens. El login es `POST /auth/login` del API Gateway (`ms-api-gateway`, puerto 5000),
con los usuarios demo `admin`, `nutricionista`, `paciente`, `cocina` y `repartidor` (ver el README del gateway).

## Endpoints y roles (S7, S4)

El rol viaja en el claim `rol` del JWT que emite el API Gateway; secreto, issuer y audience salen de
`Jwt__Secret`, `Jwt__Issuer` y `Jwt__Audience`. Una `FallbackPolicy` exige usuario autenticado en todo
endpoint que no declare roles, así que un endpoint nuevo nunca queda abierto por olvido.

| Método y ruta | Roles |
|---|---|
| `POST /api/pacientes` | admin, nutricionista |
| `GET /api/pacientes` | admin, nutricionista |
| `GET /api/pacientes/{id}` | admin, nutricionista, paciente (solo el propio) |
| `GET /api/pacientes/{id}/evolucion` | admin, nutricionista, paciente (solo el propio) |
| `POST /api/pacientes/{id}/consulta-inicial` | admin, nutricionista |
| `POST /api/pacientes/{id}/evaluaciones` | admin, nutricionista |
| `POST /api/pacientes/{id}/asignar-nutricionista` | admin |
| `POST /api/pacientes/{id}/desactivar` | admin |
| `GET /api/integracion/eventos-recibidos?cantidad=1..200` | admin |
| `GET /health` | público (lo consulta Consul) |

**Pertenencia (S4).** Con rol `paciente`, el claim `paciente_id` tiene que ser igual al `{id}` de la ruta
(se compara con `Guid.TryParse`). Si es de otro paciente, falta o no es un Guid, la respuesta es
403 `ACCESO_DENEGADO`, con el mismo mensaje que un rol insuficiente.

**Un solo rol (S8).** Un token con más de un `rol` (por ejemplo `["paciente","admin"]`) queda sin rol
(`OnTokenValidated`), así que todo endpoint con roles responde 403, igual que el gateway.

## Respuestas (A5, S27)

Todo éxito es **200 con cuerpo JSON** en camelCase; no hay 201 ni 204. Las cinco escrituras
(`POST /api/pacientes`, `consulta-inicial`, `evaluaciones`, `asignar-nutricionista`, `desactivar`)
devuelven el paciente exactamente como lo devuelve `GET /api/pacientes/{id}` (`PacienteDetalleDto`).

## Reglas de estado del paciente (T29)

- La evaluación de seguimiento parte de la consulta inicial (caso de estudio): sin ella, 409
  `CONSULTA_INICIAL_REQUERIDA`.
- Un paciente inactivo no admite consulta inicial, evaluaciones ni cambio de nutricionista: 409 `PACIENTE_INACTIVO`.
- `planId` vacío en una evaluación ⇒ 400 `ID_INVALIDO` (nunca se guarda `Guid.Empty`, D6).
- **Advertencia aceptada:** el email del paciente no es único (no hay índice único); decisión del usuario
  en el Log L56 del plan, para no migrar datos existentes.

## Evolución del paciente (S14)

`GET /api/pacientes/{id}/evolucion` devuelve la consulta inicial (`fecha`, `peso`, `altura`) y las
evaluaciones ordenadas por `fecha` ascendente. Cada evaluación trae `fecha`, `peso`,
`medidas { cintura, cadera, imc }`, `adherencia`, `observaciones` y `tendencia` respecto de la anterior
(`MEJORA` si bajó el peso, `ESTABLE` si no cambió, `RETROCESO` si subió; `null` en la primera). La
tendencia la calcula el dominio (`Paciente.EvolucionDeMediciones` → `EvaluacionSeguimiento.CompararConAnterior`).
Sin consulta inicial, `consultaInicial` es `null`; un id inexistente responde 400 `PACIENTE_NO_ENCONTRADO`.

## Errores (S19, S27)

Todo error responde `{ "codigo": "...", "mensaje": "..." }`. Ninguna entrada del cliente produce un 500
(lo traduce `Middleware/ExceptionHandlingMiddleware`; los errores del framework, `UseStatusCodePages` y
`InvalidModelStateResponseFactory`; 401/403, los eventos del JwtBearer). No se usa 422. Los casos genéricos
usan el código y el mensaje exactos del catálogo común (`Middleware/ErroresGenericos`, REGLAS-MINIMAS §2.2
D2.1). El 404 queda solo para un path que no existe.

| Código | HTTP | Significado |
|---|---|---|
| `SOLICITUD_INVALIDA` | 400 | Cuerpo o query ilegible (JSON mal formado, campo obligatorio ausente) |
| `ID_INVALIDO` | 400 | Un identificador mal formado en la ruta o vacío (`Guid.Empty`), con el nombre del campo |
| `VALOR_INVALIDO` | 400 | Un valor que no se pudo interpretar (`ArgumentException`, `FormatException`), sin el texto de la excepción |
| `NOMBRE_REQUERIDO`, `APELLIDO_REQUERIDO` | 400 | Nombre o apellido vacíos |
| `CONTACTO_REQUERIDO`, `EMAIL_REQUERIDO`, `DIRECCION_REQUERIDA`, `TELEFONO_REQUERIDO` | 400 | Datos de contacto faltantes |
| `PESO_INVALIDO`, `ALTURA_INVALIDA` | 400 | Peso o altura menor o igual a cero |
| `CINTURA_INVALIDA`, `CADERA_INVALIDA`, `IMC_INVALIDO`, `MEDIDAS_REQUERIDAS` | 400 | Medidas de la evaluación no válidas |
| `HABITOS_REQUERIDOS`, `ANTECEDENTES_REQUERIDOS`, `ANAMNESIS_REQUERIDA` | 400 | Anamnesis incompleta |
| `ADHERENCIA_INVALIDA` | 400 | Adherencia distinta de `Alta`, `Media`, `Baja` |
| `EVALUACION_ANTERIOR_REQUERIDA` | 400 | Comparación de tendencia sin evaluación anterior (uso interno del dominio) |
| `CANTIDAD_DE_EVENTOS_INVALIDA` | 400 | `cantidad` fuera de 1..200 en `eventos-recibidos` |
| `PACIENTE_NO_ENCONTRADO` | 400 | El paciente no existe (id bien formado) |
| `DATO_FUERA_DE_RANGO` | 400 | Un texto o número excede la longitud o la precisión de la columna |
| `NO_AUTENTICADO` | 401 | Sin token o token inválido |
| `ACCESO_DENEGADO` | 403 | Rol insuficiente, token con varios roles o recurso de otro paciente |
| `RECURSO_NO_ENCONTRADO` | 404 | La ruta no existe (único 404) |
| `METODO_NO_PERMITIDO` | 405 | Método HTTP no permitido en la ruta |
| `CONSULTA_INICIAL_YA_REGISTRADA` | 409 | El paciente ya tiene consulta inicial |
| `CONSULTA_INICIAL_REQUERIDA` | 409 | Evaluación de seguimiento sin consulta inicial |
| `PACIENTE_INACTIVO` | 409 | Consulta, evaluación o asignación sobre un paciente inactivo |
| `PACIENTE_YA_INACTIVO` | 409 | El paciente ya estaba inactivo |
| `CONFLICTO_DE_DATOS` | 409 | Índice único o FK |
| `CONFLICTO_DE_CONCURRENCIA` | 409 | El recurso cambió en otra operación |
| `SOLICITUD_DEMASIADO_GRANDE` | 413 | El cuerpo supera el tamaño máximo |
| `TIPO_DE_CONTENIDO_NO_SOPORTADO` | 415 | `Content-Type` no soportado |
| `SERVICIO_NO_DISPONIBLE` | 503 | Base de datos o broker inalcanzables |
| `ERROR_INTERNO` | 500 | Bug real del servidor (mensaje fijo, nunca el de la excepción) |

El dominio lanza `DomainException(codigo, mensaje, TipoError)` con los códigos de `Domain/Errores/ErroresPaciente.cs`
(`Validacion` ⇒ 400, `Conflicto` ⇒ 409, `NoEncontrado` ⇒ 400).

## Salud (S8, H2)

`GET /health` (público) ejecuta dos comprobaciones y responde el JSON común de todos los servicios,
sin descripciones ni excepciones:

```json
{ "estado": "DISPONIBLE", "componentes": [ { "nombre": "baseDeDatos", "estado": "DISPONIBLE" }, { "nombre": "broker", "estado": "DISPONIBLE" } ] }
```

- `baseDeDatos`: conexión real a SQL Server a través del `PacientesDbContext`.
- `broker`: la conexión compartida (`RabbitMqConexion`) está abierta o se puede abrir (timeout 3 s).
  Con `RabbitMq:Habilitado=false` (tests, sin broker) se informa `DISPONIBLE`, porque no hay relay ni
  consumidor que vigilar.

Si alguna falla responde **503** con `NO_DISPONIBLE` y Consul deja de enrutar a la instancia.

## Inbox (M3, M5, M6)

`Messaging/ProcesadorMensajeIntegracion` registra cada mensaje en `EventosProcesados` por su `MessageId`, en
el mismo `SaveChanges` que el manejador; una reentrega se ignora. Un payload que no es JSON viola el contrato y
va directo a la DLQ sin dejar fila. `ConsumidorEventosIntegracion` solo traduce el resultado a ack, DLQ o un
reintento. Lo prueba `InboxIntegrationTests` contra SQL Server real.

## Fechas de auditoría (S21, S23)

`Paciente`, `ConsultaInicial` y `EvaluacionSeguimiento` guardan `FechaCreacion` y `FechaModificacion`
(`datetimeoffset`, propiedades sombra de EF). Las fija `PacientesDbContext.SaveChanges*` con el
`TimeProvider` inyectado, en la hora de `America/La_Paz` (`ZonaNegocio`, -04:00); registrar una consulta
o una evaluación también actualiza la `FechaModificacion` del paciente. Los GET las devuelven como
`fechaCreacion` / `fechaModificacion` en ISO 8601 con `-04:00` (`GET /api/pacientes`, `GET /{id}` y, por
consulta y evaluación, `GET /{id}/evolucion`). La migración `AuditoriaFechas` es aditiva: completa las filas
existentes con `SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00')`. Outbox (`OcurridoEn`, `ProcesadoEn`), inbox
(`RecibidoEn`) y `fechaRegistro` de `paciente.registrado` se toman del mismo reloj, en UTC.

## Migraciones

La API aplica las migraciones al arrancar (`Database:MigrarAlArrancar`, `true` por defecto; solo los
tests de base caída lo ponen en `false`).

```
dotnet ef migrations add <Nombre> --project MsPacientesEvaluacion.Infrastructure --startup-project MsPacientesEvaluacion.Api
```

## Tests

```
dotnet test MsPacientesEvaluacion.Tests             # dominio, handlers y arquitectura (A2)
dotnet test MsPacientesEvaluacion.IntegrationTests  # requiere Docker: SQL Server real (Testcontainers)
dotnet test MsPacientesEvaluacion.ContractTests     # requiere Docker; lee el pact de ../ms-produccion-alimentos/pacts
```

Los tests de integración y de contrato levantan un contenedor `mcr.microsoft.com/mssql/server:2022-latest`
propio, aplican las migraciones reales y no borran ni truncan datos: cada test crea sus pacientes. El
pact lo escribe el consumidor (`ms-produccion-alimentos`, ContractTests); hay que correr ese proyecto
antes si el archivo no existe.

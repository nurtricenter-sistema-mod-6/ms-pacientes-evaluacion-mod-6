# ms-pacientes-evaluacion

Microservicio **BC1 · Pacientes y evaluación** del sistema **Nur-tricenter**. Registra pacientes, la
consulta inicial (medición más anamnesis), las evaluaciones de seguimiento, la asignación de
nutricionista y la desactivación, y expone la evolución de las mediciones al propio paciente.

Publica `paciente.registrado` y `evaluacion.registrada` en RabbitMQ con Transactional Outbox. Contratos y
facturación consume los dos con efecto; producción solo registra `paciente.registrado` en su log.

Propaga `X-Correlation-Id` (H3): lo devuelve en toda respuesta (lo genera si falta o no es válido), lo guarda
en cada fila del outbox y lo publica como propiedad AMQP `correlation_id`; al consumir, toma el del mensaje.

El diseño completo (modelo, invariantes, errores, persistencia, mensajería) está en
[`docs/DESIGN.md`](docs/DESIGN.md); las reglas de trabajo y las reglas comunes del sistema, en
[`CLAUDE.md`](CLAUDE.md).

## Tecnología

.NET 8, ASP.NET Core, MediatR 12.5.0 (CQRS), EF Core 8 sobre SQL Server 2022, JWT con roles,
RabbitMQ.Client y Consul.

## Ejecución

```powershell
docker compose up -d --build          # pacientes_db (SQL Server) y pacientes_api (5144 -> 8080)
dotnet run --project MsPacientesEvaluacion.Api   # local, con appsettings.json
```

El compose usa la red externa `nurtricenter_net`, donde ya deben estar Consul, RabbitMQ y el API Gateway.
La configuración se lee de `ConnectionStrings:PacientesConnection`, `RabbitMq:*`, `ServiceDiscovery:*` y
`Jwt:*` (variables con doble guion bajo; detalle en `docs/DESIGN.md` §17). Las migraciones se aplican al
arrancar (`Database:MigrarAlArrancar`, `true` por defecto).

```powershell
dotnet ef migrations add <Nombre> --project MsPacientesEvaluacion.Infrastructure --startup-project MsPacientesEvaluacion.Api
```

## Usuarios de prueba

El servicio no emite tokens. El login es `POST /auth/login` del API Gateway (puerto 5000), con los
usuarios demo `admin`, `nutricionista`, `paciente`, `cocina` y `repartidor`.

## Endpoints y roles

El rol viaja en el claim `rol` del JWT que emite el gateway; el servicio lo vuelve a validar con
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

- **Pertenencia (S4).** Con rol `paciente`, el claim `paciente_id` tiene que ser igual al `{id}` de la ruta
  (se compara con `Guid.TryParse`). Si es de otro paciente, falta o no es un Guid: 403 `ACCESO_DENEGADO`,
  con el mismo mensaje que un rol insuficiente.
- **Un solo rol (S8).** Un token con más de un `rol` queda sin rol (`OnTokenValidated`): todo endpoint con
  roles responde 403, igual que el gateway.
- **Respuestas (A5).** Todo éxito es 200 con JSON en camelCase, nunca 201 ni 204. Las cinco escrituras
  devuelven el paciente como `GET /api/pacientes/{id}` (`PacienteDetalleDto`).
- **Errores (D2, D2.1).** Todo error responde `{ "codigo": "...", "mensaje": "..." }`; ninguna entrada del
  cliente produce un 500 y no se usa 422. Un paciente inexistente es 400 `PACIENTE_NO_ENCONTRADO`; el 404
  queda solo para un path que no existe. Catálogo completo en `docs/DESIGN.md` §13.

## Reglas del paciente

- La evaluación de seguimiento parte de la consulta inicial: sin ella, 409 `CONSULTA_INICIAL_REQUERIDA`.
- Un paciente inactivo no admite consulta inicial, evaluaciones ni cambio de nutricionista: 409 `PACIENTE_INACTIVO`.
- `planId` vacío en una evaluación ⇒ 400 `ID_INVALIDO` (nunca se guarda `Guid.Empty`, D6).
- El email del paciente no es único (sin índice único): decisión aceptada para no migrar datos existentes.

## Evolución del paciente

`GET /api/pacientes/{id}/evolucion` devuelve la consulta inicial (`fecha`, `peso`, `altura`) y las
evaluaciones ordenadas por `fecha` ascendente, cada una con `fecha`, `peso`, `medidas { cintura, cadera, imc }`,
`adherencia`, `observaciones` y `tendencia` respecto de la anterior (`MEJORA` si bajó el peso, `ESTABLE` si
no cambió, `RETROCESO` si subió; `null` en la primera). La tendencia la calcula el dominio
(`Paciente.EvolucionDeMediciones`). Sin consulta inicial, `consultaInicial` es `null`.

## Salud

`GET /health` (público) comprueba la base y el broker y responde 200 o 503 con el JSON común, sin
descripciones ni excepciones (H2):

```json
{ "estado": "DISPONIBLE", "componentes": [ { "nombre": "baseDeDatos", "estado": "DISPONIBLE" }, { "nombre": "broker", "estado": "DISPONIBLE" } ] }
```

Con `RabbitMq:Habilitado=false` (tests, sin broker) el broker se informa `DISPONIBLE`.

## Tests

```powershell
dotnet test MsPacientesEvaluacion.Tests             # dominio, handlers, arquitectura y contrato de eventos
dotnet test MsPacientesEvaluacion.IntegrationTests  # requiere Docker: SQL Server real (Testcontainers)
```

Los tests de integración levantan su propio contenedor `mcr.microsoft.com/mssql/server:2022-latest`,
aplican las migraciones reales y no borran ni truncan datos: cada test crea sus pacientes. No hay pact
HTTP (ningún servicio consume este HTTP, A4); los dos eventos publicados se prueban en
`MsPacientesEvaluacion.Tests/Contrato/EventosPublicadosContractTests.cs`.

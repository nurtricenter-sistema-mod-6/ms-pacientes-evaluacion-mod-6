# ms-pacientes-evaluacion — Guía de trabajo

Microservicio **BC1 · Pacientes y evaluación** del sistema Nur-tricenter. Esta guía es autosuficiente:
reúne las reglas comunes del sistema que aplican a este repositorio y las reglas de trabajo.

## 1. Fuentes de verdad

| Archivo | Qué es |
|---|---|
| `CLAUDE.md` (este) | Reglas comunes del sistema (§5) y reglas de trabajo. Manda sobre `docs/DESIGN.md` |
| `docs/DESIGN.md` | Cómo está hecho el servicio, en 21 secciones: modelo, invariantes (§6), errores (§13), eventos (§9) |
| `README.md` | Resumen: ejecución, endpoints y roles |
| `INCOHERENCIAS.md` (raíz del repo `nurtricenter-sistema-mod-6`) | Registro global de contradicciones. Solo existe desde la primera (§4) |

- **El código es la verdad cuando un documento lo contradice (G3).** Se corrige uno de los dos; nunca quedan distintos.
- **Los contratos de integración son comunes al sistema (G1, G2).** Se cambian en este orden: catálogo de eventos, productor, consumidores. Ningún payload publicado cambia sin coordinarlo con los equipos consumidores.

## 2. El servicio

| Aspecto | Valor |
|---|---|
| Stack | .NET 8, ASP.NET Core, EF Core 8, SQL Server 2022, MediatR **12.5.0**, RabbitMQ.Client, Consul |
| Puerto | 5144 en el host, 8080 en el contenedor |
| Nombre en Consul (H1) | `pacientes`; el gateway lo expone en `/pacientes/**` quitando el prefijo |
| Base | SQL Server propia, `NurTricenterPacientes` |
| Cola (M1, M2) | `ms-pacientes.eventos`, con DLQ `ms-pacientes.eventos.dlq` |
| Publica | `paciente.registrado` y `evaluacion.registrada` (`tipo` siempre `"CONTROL"`), con Outbox |
| Consume | `entrega.confirmada` e `incidencia_entrega.registrada` (ms-logistica): read model `HistorialEntregas` (R-4), expuesto en `GET /api/pacientes/{id}/entregas` |

Capas: `Domain` ← `Application` ← `Infrastructure` / `Api`.
- Domain no importa ORM, web, broker ni MediatR; Application no usa EF Core (A2). Lo vigila `Tests/Arquitectura/CapasTests.cs`.
- Los handlers de comando viven en Application; los de consulta en `Infrastructure/Queries/`, con el record de la query en Application. MediatR escanea los dos ensamblados.
- Un solo agregado, `Paciente`; las invariantes I1–I17 están en `docs/DESIGN.md` §6.

## 3. Comandos

```powershell
dotnet build
dotnet test                                         # suite completa (la integración necesita Docker)
dotnet test MsPacientesEvaluacion.Tests             # unitarias y contrato de eventos, sin Docker
dotnet test MsPacientesEvaluacion.IntegrationTests  # SQL Server real con Testcontainers (Docker)
dotnet ef migrations add <Nombre> --project MsPacientesEvaluacion.Infrastructure --startup-project MsPacientesEvaluacion.Api
docker compose up -d --build                        # necesita la red externa nurtricenter_net (Consul, RabbitMQ, gateway)
```

Las migraciones se aplican al arrancar. Las pruebas e2e del sistema viven en el repositorio de sistema `nurtricenter-sistema-mod-6`.

## 4. Cómo trabajamos

- **Plan antes de código.** Todo cambio que no sea trivial empieza con un plan concreto (qué regla, qué archivos, qué tests) y espera la aprobación del usuario.
- **Test primero.** Para cada regla: test en rojo observado (RED), implementación, test en verde (GREEN). Un test nunca se hace pasar tocando el código a ciegas: si revela que el código contradice la especificación, se aplica el protocolo de incoherencias.
- **La documentación se actualiza en el mismo cambio que el código**: `docs/DESIGN.md`, `README.md` y esta guía cuando el cambio los toca.
- **Commits.** Solo cuando el usuario lo pide. Conventional Commits en español, en imperativo y sin punto final (`fix(pacientes): rechazar planId vacío en la evaluación`). Sin atribución de IA.
- **Prohibido:** `git push`, `git reset --hard`, `git clean`, `dotnet ef migrations remove`, `dotnet ef database drop` y cualquier borrado de datos.
- **Al cerrar un bloque:** build y suite completa. Se informa el resultado real, incluido lo que no se pudo probar (por ejemplo, la integración sin Docker).

### Protocolo de incoherencias — parada obligatoria

Si dos fuentes se contradicen (documento contra documento, o documento contra código):

1. No la resuelvas por tu cuenta ni elijas la opción que te parezca mejor.
2. No escribas código que dependa del punto en disputa; si podés avanzar con otra parte, seguí y dejalo aislado.
3. Registrala con la skill `/incoherencia`. La primera vez crea el `INCOHERENCIAS.md` global del repositorio de sistema `nurtricenter-sistema-mod-6` (clonado al lado de este: `../nurtricenter-sistema-mod-6/INCOHERENCIAS.md`), con la plantilla, y la entrada `INC-1` en estado `ABIERTA`.
4. Empezá la respuesta con `⚠ INC-<n>`, con las opciones y tu recomendación.
5. Solo el usuario decide. Cuando decida, se anota su decisión en la entrada y pasa a `RESUELTA`.

Detección (`.claude/`):

| Mecanismo | Cuándo | Qué hace |
|---|---|---|
| `hooks/incoherencias-abiertas.ps1` | Al abrir sesión | Lista las entradas `ABIERTA` de `INCOHERENCIAS.md`, si existe |
| `hooks/chequeos-reglas.ps1` | Después de cada `Edit`/`Write` | Grep sin IA de violaciones fáciles: reloj real en Domain/Application (D7), `Parse` en lugar de `TryParse` (D2), 201/204/422 (A5). Avisa y no bloquea. Con `-Todos` revisa todo el repositorio |
| `/verificar-coherencia` | Cuando se pide | Corre el grep y el agente `auditor-coherencia` (solo lectura); muestra las candidatas y registra solo las que el usuario confirma |

## 5. Reglas comunes del sistema

**DEBE** = obligatoria. **DEBERÍA** = recomendada; si no se cumple, se justifica.

**Gobierno.** G1: lo transversal (estas reglas y el catálogo de eventos) tiene una sola fuente de verdad, y los documentos del servicio no la contradicen. G2: un contrato se cambia en el orden catálogo, productor, consumidores. G3: el código es la verdad frente a un documento.

**Arquitectura (A).**
- A1: dependencias hacia adentro (Api → Application → Domain, Infrastructure implementa los puertos); Domain sin ORM, web, broker ni serialización.
- A2: Application sin ORM; las queries que lo necesitan tienen su handler en Infrastructure.
- A3: eventos de dominio separados de los de integración; la traducción ocurre en el borde, nunca en el agregado.
- A4: nada de HTTP síncrono entre servicios en tiempo de ejecución. Nadie consume el HTTP de este servicio, por eso no hay pact HTTP.
- A5: todo éxito es **200 con cuerpo JSON** en camelCase, nunca 201 ni 204; una creación o un comando devuelven el recurso como su GET. Toda respuesta es JSON, también los errores y `/health`.

**DDD (D).**
- D1: invariantes dentro del agregado, antes de mutar, citando su código (`// I10 (caso de estudio)`). El handler no decide reglas del agregado.
- D2: todo fallo de negocio esperable es 400 o 409, nunca 500. **Nunca `Parse`, siempre `TryParse`** con lo que llega de afuera (cuerpo, ruta, query, payload de un evento, configuración). Excepciones: la configuración que se lee al arrancar puede fallar rápido (el secreto JWT), y las conversiones de EF (`HasConversion`) de valores que escribió el propio servicio pueden usar `Parse`, porque un valor desconocido en la base es corrupción. Id mal formado o vacío: 400 `ID_INVALIDO`, nunca 404 (sin restricciones `:guid` en las rutas). Id bien formado que no existe: **400** `<ENTIDAD>_NO_ENCONTRADO`. 404 solo para un path inexistente. Cada error de negocio tiene un código único y un mensaje en español con tilde. No se usa 422.
- D3: un agregado por transacción; lo que afecta a otro viaja por evento.
- D4: cada regla del caso de estudio vive solo en su BC dueño. Este servicio es dueño de la evolución de mediciones visible para el paciente; contratos decide la facturación de controles con `evaluacion.registrada`.
- D5: todo cambio de estado que otro BC necesita conocer emite un evento.
- D6: nunca se completa un dato faltante con un valor inventado (`Guid.Empty`): es un estado del modelo o un error.
- D7: el «hoy» del negocio se calcula en `America/La_Paz` con `TimeProvider` inyectado, nunca con `DateTime.Now`, `DateTime.UtcNow` ni `DateTime.Today` en Domain o Application. `UtcNow` solo en metadatos de infraestructura (outbox, inbox).
- D8: todo lo que se crea o se modifica guarda `FechaCreacion` y `FechaModificacion` como `datetimeoffset`; las fija la persistencia, nunca el handler, y se devuelven en UTC-4 con `-04:00`.

**D2.1 — catálogo genérico de errores.** Todo error responde `{ "codigo": "...", "mensaje": "..." }`. Los casos que no son de negocio usan exactamente estos códigos y mensajes (`Api/Middleware/ErroresGenericos.cs`); el detalle técnico va al log, nunca a la respuesta. `{campo}` va en camelCase.

| Caso | HTTP | `codigo` | `mensaje` |
|---|---|---|---|
| Bug real | 500 | `ERROR_INTERNO` | Ocurrió un error interno. Intente nuevamente o contacte al administrador. |
| Base o broker inalcanzable | 503 | `SERVICIO_NO_DISPONIBLE` | El servicio no está disponible en este momento. Intente nuevamente en unos segundos. |
| Índice único o FK | 409 | `CONFLICTO_DE_DATOS` | La operación entra en conflicto con datos existentes. |
| Concurrencia optimista | 409 | `CONFLICTO_DE_CONCURRENCIA` | El recurso fue modificado por otra operación. Consúltelo de nuevo e intente otra vez. |
| Cuerpo ilegible o campo con valor ilegible (binding) | 400 | `SOLICITUD_INVALIDA` | El campo '{campo}' no tiene un valor válido. — o, sin campo: La solicitud no es válida. |
| Valor rechazado por el dominio (`ArgumentException`) | 400 | `VALOR_INVALIDO` | Un valor de la solicitud no es válido. |
| Id mal formado o vacío | 400 | `ID_INVALIDO` | El identificador '{campo}' no tiene un formato válido. |
| Longitud o rango excedido en la base | 400 | `DATO_FUERA_DE_RANGO` | Un valor de la solicitud excede la longitud o el rango permitido. |
| Cuerpo demasiado grande | 413 | `SOLICITUD_DEMASIADO_GRANDE` | La solicitud supera el tamaño máximo permitido. |
| Content-Type no soportado | 415 | `TIPO_DE_CONTENIDO_NO_SOPORTADO` | El tipo de contenido de la solicitud no está soportado. |
| Path inexistente | 404 | `RECURSO_NO_ENCONTRADO` | El recurso solicitado no existe. |
| Método no permitido | 405 | `METODO_NO_PERMITIDO` | El método HTTP no está permitido en este recurso. |
| Sin token o token inválido | 401 | `NO_AUTENTICADO` | Se requiere un token válido emitido por el API Gateway. |
| Rol insuficiente o recurso ajeno | 403 | `ACCESO_DENEGADO` | No tiene permiso para realizar esta operación. |

Un error de negocio usa su código propio (`Domain/Errores/ErroresPaciente.cs`, `docs/DESIGN.md` §13), nunca uno de esta tabla.

**Mensajería (M).**
- M1: un único exchange topic durable, `nurtricenter.events`; routing keys `<entidad>.<participio>` en snake_case; una cola durable por servicio.
- M2: DLX `nurtricenter.events.dlx` y una cola `<cola>.dlq`; nada se descarta.
- M3: un fallo transitorio se reintenta una vez y después va a la DLQ; un payload que viola el contrato o que rechaza una regla de negocio (`DomainException`) va directo a la DLQ.
- M4: el Outbox se escribe en la misma transacción que el agregado; un relay publica con publisher confirms y `message_id` es el Id de la fila. El relay toma las filas con bloqueo de fila que salta las bloqueadas (cada fila la publica una sola réplica) y aparta una fila (`FallidoEn`) tras 10 intentos fallidos con el broker disponible; una caída del broker no cuenta intentos.
- M5: el Inbox (`message_id`) se guarda en la misma transacción que el efecto del manejador. M6: los manejadores además son idempotentes.
- M7: Ids UUID en texto, fechas de negocio `YYYY-MM-DD` (los instantes de auditoría, timestamp ISO 8601); cada evento conserva el estilo de su productor (.NET camelCase, Python snake_case) y los consumidores toleran los dos.
- M8: todo evento publicado tiene un consumidor con efecto o está marcado como informativo en el catálogo.

**Seguridad (S).**
- S1: el gateway es la única entrada pública. S2: el servicio vuelve a validar el JWT, con la autenticación activa por defecto.
- S3: cada endpoint declara sus roles (matriz de roles del gateway).
- S4: con rol `paciente`, el recurso tiene que ser suyo según el claim `paciente_id` (lo emite el gateway); sin él, 403.
- S6: secreto, issuer y audience salen de `JWT_SECRET`, `JWT_ISSUER` y `JWT_AUDIENCE` (`Jwt__Secret`, `Jwt__Issuer`, `Jwt__Audience`). Ningún secreto se versiona ni tiene valor por defecto: el JWT, las credenciales de RabbitMQ y la contraseña de la base salen del `.env` (no versionado; `.env.example` con marcadores), y el servicio o el compose no arrancan si falta uno (R-8). `JWT_ISSUER` y `JWT_AUDIENCE` **no son secretos**: tienen valor por defecto (`nurtricenter-gateway`, `nurtricenter-api`) en el compose y en la configuración, deben ser iguales en el gateway y en los seis servicios y el `.env` puede sobrescribirlos. Solo `appsettings.Development.json` (JWT y `guest`/`guest`) y los tests (`TokenDePrueba.Secreto`) llevan un secreto; la cadena de conexión no está en ningún `appsettings` y sin `ConnectionStrings:PacientesConnection` el servicio no arranca (`CadenaDeConexionTests`). Con `RabbitMq:Habilitado=true`, sin `RabbitMq:UserName`/`Password` el servicio no arranca (`CredencialesRabbitMqTests`); `guest`/`guest` solo en `appsettings.Development.json`.
- S8: `FallbackPolicy` autenticada; solo `/health` es anónimo. Un token con más de un `rol` no tiene ninguno: 403.

**Descubrimiento y salud (H).** H1: registro en Consul con el nombre que usa el gateway (cada instancia lo comprueba periódicamente y lo rehace si Consul lo perdió, R-1) y check HTTP a `/health`. H2: `/health` comprueba base y broker y responde 200 o 503 con `{"estado":"DISPONIBLE"|"NO_DISPONIBLE","componentes":[{"nombre":"baseDeDatos",...},{"nombre":"broker",...}]}`, sin descripciones ni excepciones. H3 (DEBERÍA): propagar `X-Correlation-Id` de punta a punta. Se acepta el recibido si cumple `^[A-Za-z0-9._-]{1,64}$`; si falta o no cumple, se genera uno (nunca se rechaza la petición) y toda respuesta lo devuelve, también los errores. Cada fila del outbox guarda `CorrelationId` (el del contexto; sin contexto, uno nuevo) y el relay lo publica como propiedad AMQP `correlation_id` (una fila anterior sin valor sale con su `message_id`). El consumidor toma el `correlation_id` del mensaje (si falta o es inválido, su `message_id`) como contexto del manejador, así lo que emite lo hereda. Un job programado que escriba en el outbox abre un id nuevo por ejecución. Los logs de la petición y del mensaje lo incluyen (`Infrastructure/Correlacion/ContextoDeCorrelacion.cs`, `Api/Middleware/CorrelacionMiddleware.cs`).

**Clean Code y tests (K).**
- K1: lenguaje ubicuo del caso (Paciente, Evaluación, Plan…).
- K2: ninguna constante que decida negocio fija en un handler (el `tipo = "CONTROL"` de `evaluacion.registrada` es el contrato del evento, documentado en `docs/DESIGN.md` §18).
- K3: un handler por acción y ninguna dependencia muerta sin documentar.
- K4: un test unitario por invariante; un test de contrato por evento publicado o consumido; Outbox e Inbox con al menos un test de integración. Tests AAA, un comportamiento por test, fechas fijas; aserciones con `Assert` de xUnit (nunca FluentAssertions, que tiene licencia comercial). La integración corre contra SQL Server real (Testcontainers), nunca en memoria.

## 6. Notas del stack

- MediatR queda pineado en **12.5.0**: desde la 13 exige licencia.
- xUnit + Moq. Los tests de contrato de eventos viven en `Tests/Contrato/`: `EventosPublicadosContractTests` serializa con `JsonEventos.Opciones`, como el outbox, y `EventosConsumidosContractTests` lee los payloads consumidos en camelCase y snake_case. Clases de test por carpeta: `docs/DESIGN.md` §15.
- Los errores de dominio son `DomainException(codigo, mensaje, TipoError)`; `ExceptionHandlingMiddleware` es el único punto que los traduce a HTTP (`Validacion` 400, `Conflicto` 409, `NoEncontrado` 400).
- Las consultas usan `AsNoTracking()` y comparan el id tipado completo, nunca `.Valor`.

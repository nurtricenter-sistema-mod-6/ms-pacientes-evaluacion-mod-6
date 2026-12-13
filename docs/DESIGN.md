# ms-pacientes-evaluacion — Diseño

BC1 · Pacientes y evaluación · .NET 8, EF Core 8, MediatR 12.5.0, SQL Server 2022, RabbitMQ.Client, Consul · puerto host 5144 (8080 en el contenedor)
Si este documento y el código se contradicen, manda el código (G3): se corrige uno de los dos.

## Índice

1. [Propósito](#1-propósito)
2. [Ubicación en el sistema](#2-ubicación-en-el-sistema)
3. [Lenguaje ubicuo](#3-lenguaje-ubicuo)
4. [Historias de usuario / casos de uso](#4-historias-de-usuario--casos-de-uso)
5. [Modelo de dominio](#5-modelo-de-dominio)
6. [Invariantes](#6-invariantes)
7. [Máquinas de estado](#7-máquinas-de-estado)
8. [Eventos de dominio y políticas](#8-eventos-de-dominio-y-políticas)
9. [Integración con otros contextos](#9-integración-con-otros-contextos)
10. [Diseño CQRS](#10-diseño-cqrs)
11. [API REST](#11-api-rest)
12. [Flujos principales](#12-flujos-principales)
13. [Catálogo de errores](#13-catálogo-de-errores)
14. [Persistencia](#14-persistencia)
15. [Plan de pruebas](#15-plan-de-pruebas)
16. [Trazabilidad](#16-trazabilidad)
17. [Guía de ejecución](#17-guía-de-ejecución)
18. [Decisiones de diseño](#18-decisiones-de-diseño)
19. [Desviaciones conocidas](#19-desviaciones-conocidas)
20. [Fuera de alcance](#20-fuera-de-alcance)
21. [Integración del Módulo 5](#21-integración-del-módulo-5)

Las reglas comunes del sistema (G, A, D, M, S, H, K) y las reglas de trabajo están en [`../CLAUDE.md`](../CLAUDE.md). El [`../README.md`](../README.md) resume endpoints y roles.

---

## 1. Propósito

Es el dueño del **Paciente** y de su **evaluación nutricional**: registra al paciente, la **consulta inicial** (medición inicial más anamnesis), las **evaluaciones de seguimiento** (mediciones de control), la asignación de nutricionista y la desactivación. Expone además la **evolución** de las mediciones, que el propio paciente puede consultar.

Publica `paciente.registrado` (el alta, que otros servicios usan para armar su réplica local) y `evaluacion.registrada` (un control realizado, que contratos usa para facturar un control adicional). De logística consume `entrega.confirmada` e `incidencia_entrega.registrada` para armar el historial de entregas del paciente (§9, R-4).

No decide nada de contratos, planes, producción ni entrega.

## 2. Ubicación en el sistema

| Aspecto | Valor |
|---|---|
| Contexto | BC1 (numeración común del sistema: BC1 pacientes, BC2 plan nutricional, BC3 contratos, BC4 catering, BC5 producción, BC6 logística) |
| Rol en el context map | Proveedor aguas arriba de `paciente.registrado` y `evaluacion.registrada`. Consumidor de `entrega.confirmada` e `incidencia_entrega.registrada` de logística, que arman el historial de entregas del paciente (R-4) |
| Aguas abajo | contratos (réplica del paciente y facturación de controles), produccion (solo log) |
| Aguas arriba | logistica (historial de entregas) |
| HTTP síncrono entre servicios | Ninguno en tiempo de ejecución (A4) |
| Ruta en el gateway | `/pacientes/**`, que reenvía quitando el prefijo (`/api/pacientes/...`) |
| Nombre en Consul | `pacientes` (`ServiceDiscovery:ServiceId`); `ServiceRegistration` comprueba el registro cada `ServiceDiscovery:ReRegistroSegundos` (10) y lo rehace si Consul lo perdió (R-1, `MantenedorDeRegistro`) |
| Puerto | 5144 en el host, 8080 en el contenedor |
| Base de datos | SQL Server propia, `NurTricenterPacientes` |
| Quién consume su HTTP | Solo el gateway (clientes externos). Ningún servicio lo llama (A4), por eso no hay contratos HTTP de proveedor (§15) |

## 3. Lenguaje ubicuo

| Término | Significado en este servicio | Clase o valor |
|---|---|---|
| Paciente | Persona atendida; raíz del agregado | `Paciente` |
| Nutricionista | Profesional asignado; solo se guarda su `Guid` | `Paciente.NutricionistaId` |
| Consulta inicial | Primera medición del paciente (peso, altura) más la anamnesis. Es única | `ConsultaInicial` |
| Anamnesis | Entrevista inicial: hábitos alimenticios, antecedentes clínicos, necesidades específicas | `Anamnesis` |
| Evaluación (de seguimiento) | Medición de control posterior a la consulta inicial | `EvaluacionSeguimiento` |
| Medidas | Cintura, cadera e IMC de una evaluación | `Medidas` |
| Adherencia | Cumplimiento del plan por parte del paciente: `Alta`, `Media`, `Baja` | `NivelAdherencia` |
| Evolución | Consulta inicial y evaluaciones ordenadas por fecha, con tendencia | `Paciente.EvolucionDeMediciones` |
| Tendencia | `MEJORA` (bajó el peso), `ESTABLE` (igual) o `RETROCESO` (subió) respecto de la evaluación anterior; `null` en la primera | `EvaluacionSeguimiento.CompararConAnterior` |
| Plan | Plan nutricional (BC2) al que corresponde una evaluación; aquí solo su `PlanId` | `EvaluacionSeguimiento.PlanId` |
| Control | Tipo con que se publica toda evaluación de seguimiento | constante `"CONTROL"` |
| Historial de entregas | Entregas del catering al paciente, una por parada de ruta de logística, con su constancia o incidencia (R-4) | read model `EntregaPaciente`, tabla `HistorialEntregas` |
| Constancia | Prueba de una entrega confirmada: tipo, nombre del receptor y URL de la evidencia | `ConstanciaEntregaDto` |
| Incidencia | Entrega fallida: motivo, descripción y URL de la foto | `IncidenciaEntregaDto` |

## 4. Historias de usuario / casos de uso

| # | Como | Quiero | Endpoint |
|---|---|---|---|
| CU1 | admin o nutricionista | registrar un paciente | `POST /api/pacientes` |
| CU2 | admin o nutricionista | listar pacientes | `GET /api/pacientes` |
| CU3 | admin, nutricionista o paciente | ver un paciente (el paciente, solo el suyo) | `GET /api/pacientes/{id}` |
| CU4 | admin o nutricionista | registrar la consulta inicial | `POST /api/pacientes/{id}/consulta-inicial` |
| CU5 | admin o nutricionista | registrar una evaluación de seguimiento | `POST /api/pacientes/{id}/evaluaciones` |
| CU6 | admin | asignar otro nutricionista | `POST /api/pacientes/{id}/asignar-nutricionista` |
| CU7 | admin | desactivar un paciente | `POST /api/pacientes/{id}/desactivar` |
| CU8 | admin, nutricionista o paciente | ver la evolución de las mediciones (el paciente, solo la suya, S4) | `GET /api/pacientes/{id}/evolucion` |
| CU9 | admin | consultar los últimos eventos recibidos (apoyo a la demo) | `GET /api/integracion/eventos-recibidos` |
| CU10 | admin, nutricionista o paciente | ver el historial de entregas del catering con su constancia o incidencia (el paciente, solo el suyo, S4) | `GET /api/pacientes/{id}/entregas` |

## 5. Modelo de dominio

Un único agregado, **`Paciente`**, con hijos propios (owned por EF). El dominio no importa ORM, web, broker ni MediatR (A2; lo vigila `CapasTests`).

```mermaid
classDiagram
    direction TB
    class Paciente {
        <<Aggregate Root>>
        +PacienteId Id
        +string Nombre
        +string Apellido
        +DateOnly FechaNacimiento
        +string? NroIdentificacion
        +DatosContacto Contacto
        +Guid NutricionistaId
        +EstadoPaciente Estado
        +ConsultaInicial? ConsultaInicial
        +IReadOnlyList~EvaluacionSeguimiento~ Evaluaciones
        +IReadOnlyList~IDomainEvent~ EventosOcurridos
        +Registrar(nombre, apellido, fechaNacimiento, contacto, nutricionistaId, nroIdentificacion?)$ Paciente
        +RegistrarConsultaInicial(fecha, peso, altura, anamnesis) void
        +RegistrarEvaluacion(fecha, peso, medidas, observaciones, adherencia, planId) void
        +AsignarNutricionista(nutricionistaId) void
        +Desactivar() void
        +EvolucionDeMediciones() IReadOnlyList~SeguimientoEvaluacion~
        +LimpiarEventos() void
    }
    class ConsultaInicial {
        <<Entity>>
        +ConsultaId Id
        +DateOnly Fecha
        +decimal Peso
        +decimal Altura
        +Anamnesis Anamnesis
        +Registrar(fecha, peso, altura, anamnesis)$ ConsultaInicial
        +CalcularImc() decimal
    }
    class Anamnesis {
        <<Entity>>
        +AnamnesisId Id
        +string HabitosAlimenticios
        +string AntecedentesClinicos
        +string NecesidadesEspecificas
        +Registrar(habitosAlimenticios, antecedentesClinicos, necesidadesEspecificas)$ Anamnesis
        +TieneRestricciones() bool
    }
    class EvaluacionSeguimiento {
        <<Entity>>
        +EvaluacionId Id
        +DateOnly Fecha
        +decimal Peso
        +Medidas Medidas
        +string Observaciones
        +NivelAdherencia Adherencia
        +Guid PlanId
        +Registrar(fecha, peso, medidas, observaciones, adherencia, planId)$ EvaluacionSeguimiento
        +CompararConAnterior(anterior) string
    }
    class DatosContacto {
        <<Value Object>>
        +string Email
        +string Direccion
        +string Telefono
        +Crear(email, direccion, telefono)$ DatosContacto
    }
    class Medidas {
        <<Value Object>>
        +decimal Cintura
        +decimal Cadera
        +decimal Imc
        +Crear(cintura, cadera, imc)$ Medidas
    }
    class SeguimientoEvaluacion {
        <<Read Model>>
        +EvaluacionSeguimiento Evaluacion
        +string? Tendencia
    }
    class EstadoPaciente {
        <<Enumeration>>
        Activo
        Inactivo
        EnEvaluacion
    }
    class NivelAdherencia {
        <<Enumeration>>
        Alta
        Media
        Baja
    }
    class IDomainEvent {
        <<interface>>
    }
    class PacienteRegistrado {
        <<Domain Event>>
        +PacienteId PacienteId
        +string Nombre
        +Crear(pacienteId, nombre)$ PacienteRegistrado
    }
    Paciente "1" *-- "1" DatosContacto
    Paciente "1" *-- "0..1" ConsultaInicial
    ConsultaInicial "1" *-- "1" Anamnesis
    Paciente "1" *-- "0..*" EvaluacionSeguimiento
    EvaluacionSeguimiento "1" *-- "1" Medidas
    EvaluacionSeguimiento --> NivelAdherencia
    Paciente --> EstadoPaciente
    Paciente ..> SeguimientoEvaluacion : EvolucionDeMediciones
    Paciente --> IDomainEvent : EventosOcurridos
    PacienteRegistrado ..|> IDomainEvent
```

Los ids tipados (`PacienteId`, `ConsultaId`, `EvaluacionId`, `AnamnesisId`) son `readonly record struct` con `Crear()` (Guid nuevo) y `De(Guid)` (rechaza `Guid.Empty`); se omiten del diagrama.

| Elemento | Tipo | Notas |
|---|---|---|
| `Paciente` | Raíz | Sin setters públicos (`private set`); se crea con `Paciente.Registrar`. Guarda `NutricionistaId` como `Guid` externo, sin entidad |
| `ConsultaInicial` | Entidad hija (0..1) | Se crea con `Registrar`; `CalcularImc()` existe pero ningún handler lo usa |
| `Anamnesis` | Entidad hija de la consulta | `NecesidadesEspecificas` nulo se guarda como cadena vacía; `TieneRestricciones()` |
| `EvaluacionSeguimiento` | Entidad hija (0..n) | Colección privada `_evaluaciones` expuesta como `IReadOnlyList` (`AsReadOnly()`); solo se agrega con `RegistrarEvaluacion`. EF la mapea por el campo (`HasField("_evaluaciones")`) |
| `DatosContacto`, `Medidas` | Objetos de valor (`record`) | Se crean con `Crear`, que valida |
| `PacienteId`, `ConsultaId`, `EvaluacionId`, `AnamnesisId` | Ids tipados (`readonly record struct`) | `De(Guid.Empty)` lanza `ID_INVALIDO` con el nombre del campo (D6) |
| `SeguimientoEvaluacion` | Registro de lectura | Una evaluación con su tendencia |
| `EstadoPaciente` | Enum | `Activo`, `EnEvaluacion`, `Inactivo` (se guarda como texto) |
| `NivelAdherencia` | Enum | `Alta`, `Media`, `Baja` (se guarda como texto) |

**Read model del historial de entregas (R-4).** No es parte del agregado ni del dominio: vive en Application (`Application/ReadModels/EntregaPaciente.cs`) porque solo refleja hechos de logística.

| Elemento | Notas |
|---|---|
| `EntregaPaciente` | Una fila por `ParadaId`. Se crea con `Entrega(...)` (resultado `ENTREGADA`, con constancia) o `Incidencia(...)` (resultado `INCIDENCIA`, con motivo, descripción y `urlFoto` opcional). Constantes `Entregada`, `ConIncidencia` y `LongitudMaximaEnum` (50) |
| `ActualizarSiEsPosterior(otro)` | Toma todo el contenido de un hecho de la misma parada con `FechaHora` estrictamente posterior y devuelve `true`; un hecho igual o anterior no cambia nada (M6) |
| `IHistorialEntregasStore` | Puerto de Application: `ExistePacienteAsync`, `ObtenerAsync(paradaId)`, `Agregar`. No guarda (M5). Adaptador: `Infrastructure/Persistence/Repositories/HistorialEntregasStore.cs` |

**Creación.** El agregado y sus entidades tienen constructores privados: la única forma de crear una instancia es el método de fábrica estático (`Paciente.Registrar`, `ConsultaInicial.Registrar`, `Anamnesis.Registrar`, `EvaluacionSeguimiento.Registrar`, `Crear` en los objetos de valor), que valida antes de construir. Un segundo constructor privado sin parámetros, con `= null!` en las referencias, solo lo usa EF Core para materializar desde la base.

## 6. Invariantes

Cada una lanza `DomainException(codigo, mensaje, TipoError)` con el código de §13. Las reglas de negocio vienen del texto del caso de estudio, que no numera sus reglas; las reglas comunes citadas (D6, D2.1, D8) son las de `CLAUDE.md`.

| Código | Regla | Caso de estudio | Dónde se aplica |
|---|---|---|---|
| I1 | El nombre y el apellido del paciente no pueden estar vacíos | Registro del paciente | `Domain/Aggregates/Paciente.cs` (`Registrar`) |
| I2 | El `nutricionistaId` no puede ser `Guid.Empty` al registrar ni al asignar (D6) | Asignación de nutricionista | `Paciente.Registrar`, `Paciente.AsignarNutricionista` |
| I3 | Los datos de contacto son obligatorios y email, dirección y teléfono no pueden estar vacíos | Registro del paciente | `Paciente.Registrar`, `Domain/ValueObjects/DatosContacto.cs` |
| I4 | Un paciente nace `Activo` | Registro del paciente | `Paciente` (constructor privado) |
| I5 | Solo una consulta inicial por paciente | «Se realiza una consulta inicial» | `Paciente.RegistrarConsultaInicial` |
| I6 | Registrar la consulta inicial pasa el estado a `EnEvaluacion` | Consulta inicial | `Paciente.RegistrarConsultaInicial` |
| I7 | Peso y altura de la consulta deben ser mayores a cero; la anamnesis es obligatoria | Medición inicial | `Domain/Entities/ConsultaInicial.cs` |
| I8 | La anamnesis exige hábitos alimenticios y antecedentes clínicos no vacíos | Entrevista inicial | `Domain/Entities/Anamnesis.cs` |
| I9 | Un paciente inactivo no admite consulta inicial, evaluaciones ni cambio de nutricionista | Ciclo del paciente | `Paciente.ExigirActivo` |
| I10 | La evaluación de seguimiento parte de la consulta inicial: sin ella, `CONSULTA_INICIAL_REQUERIDA` | «Evaluaciones periódicas» posteriores a la consulta | `Paciente.RegistrarEvaluacion` |
| I11 | Peso de la evaluación mayor a cero, medidas obligatorias, `planId` distinto de `Guid.Empty` (D6) | Evaluaciones de control | `Domain/Entities/EvaluacionSeguimiento.cs` |
| I12 | Cintura, cadera e IMC deben ser mayores a cero | Mediciones de control | `Domain/ValueObjects/Medidas.cs` |
| I13 | La adherencia debe ser uno de `Alta`, `Media`, `Baja`; un número como `"99"` no vale aunque `Enum.TryParse` lo acepte | Seguimiento | `Application/Commands/RegistrarEvaluacion/RegistrarEvaluacionCommandHandler.cs` (`Enum.TryParse` más `Enum.IsDefined`) |
| I14 | Desactivar un paciente ya inactivo es un conflicto | Ciclo del paciente | `Paciente.Desactivar` |
| I15 | La tendencia de una evaluación compara su peso con el de la anterior ordenada por fecha; la primera no tiene tendencia | «Medir la evolución del paciente» | `Paciente.EvolucionDeMediciones`, `EvaluacionSeguimiento.CompararConAnterior` |
| I16 | Un id vacío o mal formado es `ID_INVALIDO` con el nombre del campo, no un 404 (D2.1) | — | `Domain/ValueObjects/PacienteId.cs`, `Api/Program.cs` (`InvalidModelStateResponseFactory`) |
| I17 | La fecha de creación y modificación las fija la persistencia, nunca el handler (D8) | — | `Infrastructure/Persistence/Auditoria.cs` |

Las reglas del historial de entregas no son invariantes del agregado sino del read model: solo pacientes conocidos, una fila por parada y gana el hecho más reciente. Viven en `Application/IntegrationEvents/Manejadores/HistorialEntregas.cs` (`RegistrarAsync`) y `EntregaPaciente.ActualizarSiEsPosterior` (§9).

## 7. Máquinas de estado

Estado del paciente (`EstadoPaciente`):

```mermaid
stateDiagram-v2
    [*] --> Activo: Registrar
    Activo --> EnEvaluacion: RegistrarConsultaInicial
    Activo --> Inactivo: Desactivar
    EnEvaluacion --> Inactivo: Desactivar
    Inactivo --> Inactivo: Desactivar (409 PACIENTE_YA_INACTIVO)
```

- Desde `Inactivo` no se admite consulta inicial, evaluación ni cambio de nutricionista (409 `PACIENTE_INACTIVO`).
- Registrar evaluaciones no cambia el estado. `EnEvaluacion` no tiene transición de salida distinta de `Inactivo`.
- La consulta inicial no es el estado, sino un dato: el requisito de I10 se comprueba con `ConsultaInicial is null`.

## 8. Eventos de dominio y políticas

| Evento de dominio | Quién lo emite | Para qué |
|---|---|---|
| `PacienteRegistrado(PacienteId, Nombre)` | `Paciente.Registrar` | El handler lo traduce al evento de integración `paciente.registrado` y limpia la lista (`LimpiarEventos`) |

El dominio no lleva instante: no lee el reloj (D7). La fecha de registro la toma el handler del `TimeProvider`.

No hay despachador de eventos de dominio: el handler de `RegistrarPaciente` recorre `EventosOcurridos` y encola en el Outbox. `evaluacion.registrada` no sale de un evento de dominio: lo encola directamente el handler de `RegistrarEvaluacion`.

## 9. Integración con otros contextos

Los contratos de integración son comunes a todo el sistema y se cambian en este orden: catálogo de eventos, productor, consumidores (G2). Aquí solo lo que hace este servicio.

### Publicados

| Routing key | Traductor | Se encola en | Notas |
|---|---|---|---|
| `paciente.registrado` | `RegistrarPacienteCommandHandler` construye `PacienteRegistradoIntegrationEvent` a partir de `PacienteRegistrado` | Outbox, misma transacción que el paciente (M4) | Lleva `nroIdentificacion` (cadena vacía si no hay) y `contacto{telefono,email,direccion}`. `fechaRegistro` es `_reloj.GetUtcNow().UtcDateTime` (UTC) |
| `evaluacion.registrada` | `RegistrarEvaluacionCommandHandler` construye `EvaluacionRegistradaIntegrationEvent` | Outbox, misma transacción que la evaluación | Lleva `pacienteId`, `evaluacionId`, `fecha` y `tipo`. `tipo` es siempre `"CONTROL"` (constante `TipoControl`): solo se publica para evaluaciones de seguimiento, y la consulta inicial no emite evento. Ver §19 |

Estilo: camelCase y enums como texto (`Infrastructure/Messaging/JsonEventos.cs`, `JsonSerializerDefaults.Web`); al leer se toleran otros estilos (M7). `OcurridoEn`, `ProcesadoEn` y `FallidoEn` del Outbox van en UTC.

### Consumidos (R-4)

Dos eventos de ms-logistica alimentan el **historial de entregas** del paciente, un read model (no un agregado) con una fila por parada en la tabla `HistorialEntregas` (§14). Los manejadores (`IManejadorEventoIntegracion`) viven en `Application/IntegrationEvents/Manejadores/` y comparten `HistorialEntregas.RegistrarAsync`: comprueban que el paciente exista, agregan la fila o llaman a `ActualizarSiEsPosterior`. Leen el payload con `PayloadEvento` y escriben por el puerto `IHistorialEntregasStore`, que no guarda: el cambio se confirma con la fila del inbox en un solo `SaveChanges` (M5).

| Routing key | Origen | Manejador | Efecto |
|---|---|---|---|
| `entrega.confirmada` | logistica | `EntregaConfirmadaManejador` | La parada queda `ENTREGADA` con su constancia (`tipo`, `receptorNombre`, `urlEvidencia`, `fechaHora`) |
| `incidencia_entrega.registrada` | logistica | `IncidenciaEntregaRegistradaManejador` | La parada queda `INCIDENCIA` con `motivo`, `descripcion` (vacía si falta), `urlFoto` (opcional) y `fechaHora` |

- **Contrato (M3).** `paradaId`, `rutaId`, `paqueteId` y `pacienteId` son obligatorios y no pueden ser `Guid.Empty` (D6); la constancia exige `tipo`, `receptorNombre`, `urlEvidencia` y `fechaHora`, y la incidencia `motivo` y `fechaHora`. Un campo ausente o ilegible lanza `ArgumentException` y un paciente que este servicio no conoce, `DomainException` `PACIENTE_NO_ENCONTRADO`: los dos van directo a la DLQ, sin fila de historial ni de inbox.
- **Idempotencia (M6).** Una parada, una fila: el mismo hecho con otro `message_id` no la cambia. Logística permite confirmar una parada que antes tuvo una incidencia, así que la fila refleja el hecho con la `fechaHora` más reciente, sin importar el orden de llegada (`EntregaPaciente.ActualizarSiEsPosterior`). Un instante sin zona (el `DateTime` UTC del productor .NET) se lee como UTC.
- **`PayloadEvento` (M7, D6).** Busca cada campo en camelCase y, si no está, en snake_case. `Id` exige un `Guid` legible distinto de `Guid.Empty`; `Texto`, un texto no vacío; `Enumerado`, un texto de hasta 50 caracteres; `Instante`, un `DateTimeOffset`; `Objeto`, un objeto anidado (`constancia`). Un payload que no es un objeto JSON, o un campo obligatorio ausente o ilegible, lanza `ArgumentException`.
- **Routing keys retiradas (M8).** `orden.cancelada`, `servicio.contratado`, `contrato.cancelado`, `contrato.completado` y `calendario.completado` no se consumen: son informativos para pacientes. La cola es durable y sus bindings sobreviven a un despliegue, así que al declarar la topología `ConsumidorEventosIntegracion.Enlazar` desenlaza (`QueueUnbind`) las de `RoutingKeysRetiradas` que no tengan manejador y enlaza las de los manejadores registrados; si no, esos eventos llegarían sin manejador y caerían a la DLQ. Desenlazar un binding que no existe no falla, y una clave que vuelva a tener manejador no se desenlaza (`TopologiaConsumidorTests`).
- **Textos.** `tipo` y `motivo` son enums del productor: uno de más de 50 caracteres viola el contrato (`ArgumentException`, DLQ directa). Receptor, descripción y URLs se guardan sin límite, como en ms-logistica: un texto largo nunca deja una entrega fuera del historial.

### Idempotencia y fallos

- **Inbox (M5, M6):** `ProcesadorMensajeIntegracion` busca el `MessageId` en `EventosProcesados`; si existe devuelve `Duplicado` y el consumidor hace `ack`. Si no, ejecuta el manejador y guarda la fila del inbox con `SaveChanges`.
- **`MessageId`:** el de la propiedad AMQP; si falta, el hash SHA-256 de `routingKey + cuerpo`.
- **Correlación (H3):** `ProcesadorMensajeIntegracion` establece como contexto el `correlation_id` AMQP del mensaje si es válido (`^[A-Za-z0-9._-]{1,64}$`), o su `MessageId` si falta o no lo es (`CorrelacionDe`); inbox, efecto y lo que el manejador escriba en el outbox lo heredan. El consumidor abre un scope de log `CorrelationId` con el mismo valor.
- **DLQ (M2, M3):** un JSON inválido (`JsonException`), `ArgumentException`, `FormatException`, una regla de negocio rechazada (`DomainException`) o una routing key sin manejador se rechazan sin reencolar y van a `ms-pacientes.eventos.dlq`. Cualquier otro fallo se reintenta **una vez** (espera 1 s y `nack` con reencolado); si ya era una reentrega, va a la DLQ. La decisión vive en `ConsumidorEventosIntegracion.Clasificar` (`PoliticaDeFallosM3Tests`).
- **Read models:** `HistorialEntregas` (arriba). No mantiene réplicas de otros datos de otros contextos.

## 10. Diseño CQRS

MediatR 12.5.0. `Program.cs` escanea dos ensamblados: Application (comandos) e Infrastructure (consultas), para que Application no use el ORM (A2).

| Tipo | Nombre | Resultado | Handler vive en |
|---|---|---|---|
| Comando | `RegistrarPacienteCommand` | `Guid` (id nuevo) | `Application/Commands/RegistrarPaciente/` |
| Comando | `RegistrarConsultaInicialCommand` | `Unit` | `Application/Commands/RegistrarConsultaInicial/` |
| Comando | `RegistrarEvaluacionCommand` | `Unit` | `Application/Commands/RegistrarEvaluacion/` |
| Comando | `AsignarNutricionistaCommand` | `Unit` | `Application/Commands/AsignarNutricionista/` |
| Comando | `DesactivarPacienteCommand` | `Unit` | `Application/Commands/DesactivarPaciente/` |
| Consulta | `ListarPacientesQuery` | `List<PacienteDto>` | `Infrastructure/Queries/ListarPacientesQueryHandler.cs` |
| Consulta | `ObtenerPacientePorIdQuery` | `PacienteDetalleDto` | `Infrastructure/Queries/ObtenerPacientePorIdQueryHandler.cs` |
| Consulta | `ObtenerEvolucionPacienteQuery` | `EvolucionPacienteDto` | `Infrastructure/Queries/ObtenerEvolucionPacienteQueryHandler.cs` |
| Consulta | `ObtenerEntregasPacienteQuery` | `HistorialEntregasDto` | `Infrastructure/Queries/ObtenerEntregasPacienteQueryHandler.cs` |

- Los comandos cargan el agregado con `IPacienteRepository.ObtenerPorId`, ejecutan el método del dominio y confirman con `IUnitOfWork.GuardarCambios` (un agregado por transacción, D3).
- **Unidad de trabajo.** El repositorio no expone `GuardarCambios`: lo llama el handler una sola vez al final. Repositorio, Outbox y `UnitOfWork` comparten el mismo `PacientesDbContext` del scope de la petición, así que un único `SaveChangesAsync` confirma agregado y mensaje en una transacción.
- Las consultas usan `AsNoTracking()` y comparan el id tipado completo (`p.Id == pacienteId`), nunca `.Valor`. Las fechas de auditoría son propiedades sombra: se leen con `EF.Property` y se convierten a UTC-4 con `ZonaNegocio.EnZona`.
- El listado y el detalle proyectan directo al DTO con `Select` (EF trae solo las columnas necesarias y no carga el agregado). La evolución sí carga el agregado, porque la tendencia es lógica de dominio, y lee las fechas de auditoría en una segunda consulta proyectada.
- La tendencia de la evolución la calcula el dominio, no la consulta (`Paciente.EvolucionDeMediciones`); el handler solo agrega las fechas de auditoría.
- El historial de entregas primero comprueba que el paciente exista (si no, 400 `PACIENTE_NO_ENCONTRADO`) y después lee `HistorialEntregas` sin seguimiento, ordenado por `FechaHora` descendente, con `FechaHora` y auditoría en -04:00.
- Los eventos consumidos no pasan por MediatR: el consumidor despacha al `IManejadorEventoIntegracion` de su routing key (§9).
- No hay pipeline de validación ni de transacciones: la validación vive en el dominio y en los objetos de valor.

## 11. API REST

Autenticación por defecto (S2, S8): `FallbackPolicy` que exige usuario autenticado; solo `/health` es anónimo. Cada acción declara sus roles (S3). El token lo emite el gateway (`POST /auth/login`); el servicio lo valida de nuevo con `Jwt:Secret`, `Jwt:Issuer` y `Jwt:Audience`, y el rol viaja en el claim `rol`. Los nombres de campo van en camelCase.

| Método | Ruta | Roles | Éxito (200) | Errores propios |
|---|---|---|---|---|
| POST | `/api/pacientes` | admin, nutricionista | `PacienteDetalleDto` (como su GET) | 400 `NOMBRE_REQUERIDO`, `APELLIDO_REQUERIDO`, `EMAIL_REQUERIDO`, `DIRECCION_REQUERIDA`, `TELEFONO_REQUERIDO`, `ID_INVALIDO` (nutricionistaId vacío) |
| GET | `/api/pacientes` | admin, nutricionista | `PacienteDto[]` | — |
| GET | `/api/pacientes/{id}` | admin, nutricionista, paciente (solo el propio) | `PacienteDetalleDto` | 400 `PACIENTE_NO_ENCONTRADO`, `ID_INVALIDO`; 403 `ACCESO_DENEGADO` |
| GET | `/api/pacientes/{id}/evolucion` | admin, nutricionista, paciente (solo el propio) | `EvolucionPacienteDto` | 400 `PACIENTE_NO_ENCONTRADO`, `ID_INVALIDO`; 403 `ACCESO_DENEGADO` |
| GET | `/api/pacientes/{id}/entregas` | admin, nutricionista, paciente (solo el propio) | `HistorialEntregasDto` | 400 `PACIENTE_NO_ENCONTRADO`, `ID_INVALIDO`; 403 `ACCESO_DENEGADO` |
| POST | `/api/pacientes/{id}/consulta-inicial` | admin, nutricionista | `PacienteDetalleDto` | 400 `PESO_INVALIDO`, `ALTURA_INVALIDA`, `HABITOS_REQUERIDOS`, `ANTECEDENTES_REQUERIDOS`, `PACIENTE_NO_ENCONTRADO`; 409 `CONSULTA_INICIAL_YA_REGISTRADA`, `PACIENTE_INACTIVO` |
| POST | `/api/pacientes/{id}/evaluaciones` | admin, nutricionista | `PacienteDetalleDto` | 400 `PESO_INVALIDO`, `CINTURA_INVALIDA`, `CADERA_INVALIDA`, `IMC_INVALIDO`, `ADHERENCIA_INVALIDA`, `ID_INVALIDO` (planId vacío), `PACIENTE_NO_ENCONTRADO`; 409 `CONSULTA_INICIAL_REQUERIDA`, `PACIENTE_INACTIVO` |
| POST | `/api/pacientes/{id}/asignar-nutricionista` | admin | `PacienteDetalleDto` | 400 `ID_INVALIDO`, `PACIENTE_NO_ENCONTRADO`; 409 `PACIENTE_INACTIVO` |
| POST | `/api/pacientes/{id}/desactivar` | admin | `PacienteDetalleDto` | 400 `PACIENTE_NO_ENCONTRADO`; 409 `PACIENTE_YA_INACTIVO` |
| GET | `/api/integracion/eventos-recibidos?cantidad=1..200` | admin | `ReceivedIntegrationEvent[]` (`messageId`, `routingKey`, `recibidoEn`, `payload`), los más recientes del inbox primero; `cantidad` por defecto 20 | 400 `CANTIDAD_DE_EVENTOS_INVALIDA` |
| GET | `/health` | anónimo | Ver abajo | — |

**Escrituras (A5).** Las cinco escrituras responden **200 con el paciente** tal como lo devuelve `GET /api/pacientes/{id}` (`PacienteComoSuGet`): nunca 201 ni 204.

**Cuerpos.**
- `PacienteDetalleDto`: `id`, `nombre`, `apellido`, `fechaNacimiento`, `estado`, `email`, `telefono`, `tieneConsultaInicial`, `totalEvaluaciones`, `fechaCreacion`, `fechaModificacion`.
- `PacienteDto` (listado): `id`, `nombre`, `apellido`, `estado`, `totalEvaluaciones`, `fechaCreacion`, `fechaModificacion`.
- `EvolucionPacienteDto`: `pacienteId`, `consultaInicial {fecha, peso, altura, fechaCreacion, fechaModificacion}` (`null` sin consulta) y `evaluaciones[]` ordenadas por `fecha` ascendente, cada una con `id`, `fecha`, `peso`, `medidas {cintura, cadera, imc}`, `adherencia`, `observaciones`, `tendencia`, `fechaCreacion`, `fechaModificacion`.
- `HistorialEntregasDto`: `pacienteId` y `entregas[]`, la más reciente primero, cada una con `paradaId`, `rutaId`, `paqueteId`, `resultado` (`ENTREGADA` o `INCIDENCIA`), `fechaHora` (-04:00), `constancia {tipo, receptorNombre, urlEvidencia}` o `null`, `incidencia {motivo, descripcion, urlFoto}` o `null`, `fechaCreacion` y `fechaModificacion`. Un paciente sin entregas devuelve la lista vacía.
- Cuerpo de `POST /api/pacientes`: `RegistrarPacienteCommand` (`nombre`, `apellido`, `fechaNacimiento`, `email`, `direccion`, `telefono`, `nutricionistaId`, `nroIdentificacion?`). Los demás POST usan los `record` de `Api/Controllers/Requests.cs`; en ellos `necesidadesEspecificas` (consulta inicial) y `observaciones` (evaluación) son opcionales (`string?`): si faltan se guardan como cadena vacía (I8 solo exige hábitos y antecedentes).
- Un campo requerido que falta o un valor que no se puede leer responde 400 `SOLICITUD_INVALIDA` con «El campo '{campo}' no tiene un valor válido.», y `{campo}` va en camelCase como en el JSON (D2.1): el `InvalidModelStateResponseFactory` de `Program.cs` toma la ruta `$.campo` del lector JSON o, si falta el campo, pasa a camelCase el nombre de la propiedad C#.

**Roles y pertenencia (S3, S4).**
- Con rol `paciente`, `Api/Seguridad/Pertenencia.cs` exige que el claim `paciente_id` sea un `Guid` válido e igual al `{id}` de la ruta (se compara con `Guid.TryParse`). Si falta, no es un Guid o es de otro paciente, responde 403 `ACCESO_DENEGADO`, con el mismo mensaje que un rol insuficiente (`RecursoAjeno`).
- El rol `paciente` solo llega a `GET /api/pacientes/{id}`, `GET /api/pacientes/{id}/evolucion` y `GET /api/pacientes/{id}/entregas`. admin y nutricionista pasan la comprobación de pertenencia sin condición.
- **Un solo rol (S8).** `OnTokenValidated` quita todos los claims `rol` de un token que tenga más de uno, así que todo endpoint con roles responde 403, aunque uno de los roles fuera `admin`.

**`/health` (H2).** `GET /health`, público a propósito (lo consulta Consul). Comprueba la base (`AddDbContextCheck`) y el broker (`RabbitMqHealthCheck`, con timeout de 3 s). Responde 200 o 503 con este cuerpo, sin descripciones ni excepciones:

```json
{ "estado": "DISPONIBLE", "componentes": [ { "nombre": "baseDeDatos", "estado": "DISPONIBLE" }, { "nombre": "broker", "estado": "DISPONIBLE" } ] }
```

Con `RabbitMq:Habilitado=false` (tests) el broker se informa como saludable sin conectarse.

## 12. Flujos principales

### Alta de un paciente con Outbox (M4)

```mermaid
sequenceDiagram
    participant C as Cliente (vía gateway)
    participant API as PacientesController
    participant H as RegistrarPacienteCommandHandler
    participant DB as SQL Server
    participant R as ProcesadorOutbox (cada 3 s)
    participant MQ as RabbitMQ
    C->>API: POST /api/pacientes
    API->>H: RegistrarPacienteCommand
    H->>H: Paciente.Registrar, PacienteRegistrado
    H->>DB: Pacientes + OutboxMessages (un SaveChanges)
    API->>DB: ObtenerPacientePorIdQuery
    API-->>C: 200 PacienteDetalleDto
    loop cada 3 s
        R->>DB: hasta 20 pendientes con UPDLOCK, READPAST (una transacción)
        R->>MQ: publica con publisher confirms (messageId = Id de la fila)
        R->>DB: ProcesadoEn, o Intentos/UltimoError (FallidoEn al décimo), y commit
    end
```

### Evaluación de seguimiento

```mermaid
sequenceDiagram
    participant C as Nutricionista
    participant H as RegistrarEvaluacionCommandHandler
    participant P as Paciente (dominio)
    participant DB as SQL Server
    C->>H: POST /api/pacientes/{id}/evaluaciones
    H->>P: ObtenerPorId; Medidas.Crear; adherencia TryParse + IsDefined
    H->>P: RegistrarEvaluacion (activo, con consulta inicial, planId válido)
    H->>DB: evaluación + OutboxMessage evaluacion.registrada (tipo CONTROL), un SaveChanges
    H-->>C: 200 paciente
```

### Evolución consultada por el paciente (S4)

```mermaid
sequenceDiagram
    participant G as Gateway (emite token con paciente_id)
    participant API as PacientesController
    participant Q as ObtenerEvolucionPacienteQueryHandler
    G->>API: GET /api/pacientes/{id}/evolucion (rol paciente)
    API->>API: Pertenencia.PuedeAcceder (claim paciente_id == id) o 403
    API->>Q: ObtenerEvolucionPacienteQuery
    Q->>Q: paciente.EvolucionDeMediciones() + fechas de auditoría en UTC-4
    API-->>G: 200 EvolucionPacienteDto
```

### Historial de entregas (R-4)

```mermaid
sequenceDiagram
    participant MQ as ms-pacientes.eventos
    participant P as ProcesadorMensajeIntegracion
    participant M as EntregaConfirmadaManejador / IncidenciaEntregaRegistradaManejador
    participant S as HistorialEntregasStore
    participant DB as SQL Server
    MQ->>P: entrega.confirmada o incidencia_entrega.registrada
    P->>M: ManejarAsync(payload)
    M->>M: PayloadEvento (camelCase o snake_case), o ArgumentException ⇒ DLQ
    M->>S: ExistePacienteAsync, o PACIENTE_NO_ENCONTRADO ⇒ DLQ
    M->>S: ObtenerAsync(paradaId): Agregar, o ActualizarSiEsPosterior
    P->>DB: fila del historial + fila del inbox (un SaveChanges)
```

### Consumo con Inbox y DLQ (M3, M5)

```mermaid
sequenceDiagram
    participant MQ as ms-pacientes.eventos
    participant K as ConsumidorEventosIntegracion
    participant P as ProcesadorMensajeIntegracion
    participant DB as EventosProcesados
    MQ->>K: mensaje (routingKey, messageId)
    K->>P: ProcesarAsync
    P->>DB: ¿MessageId existe?
    alt duplicado
        K->>MQ: ack
    else sin manejador / JSON inválido
        K->>MQ: reject sin reencolar, va a la DLQ
    else procesado
        P->>DB: fila del inbox (mismo SaveChanges)
        K->>MQ: ack
    end
```

## 13. Catálogo de errores

Todo error responde `{ "codigo": "...", "mensaje": "..." }`. Los genéricos (401, 403, 404, 405, 413, 415, 500, 503, 409 de datos o de concurrencia, `SOLICITUD_INVALIDA`, `VALOR_INVALIDO`, `ID_INVALIDO`, `DATO_FUERA_DE_RANGO`) usan el código y el mensaje exactos del catálogo común D2.1 (tabla en `CLAUDE.md`); viven en `Api/Middleware/ErroresGenericos.cs`. Un recurso inexistente con id bien formado es 400, no 404 (D2).

Códigos propios (`Domain/Errores/ErroresPaciente.cs`):

| Código | HTTP | Mensaje | Caso |
|---|---|---|---|
| `NOMBRE_REQUERIDO` | 400 | El nombre no puede estar vacío. | Alta sin nombre |
| `APELLIDO_REQUERIDO` | 400 | El apellido no puede estar vacío. | Alta sin apellido |
| `CONTACTO_REQUERIDO` | 400 | Los datos de contacto son obligatorios. | Contacto nulo |
| `EMAIL_REQUERIDO` | 400 | El email no puede estar vacío. | Contacto sin email |
| `DIRECCION_REQUERIDA` | 400 | La dirección no puede estar vacía. | Contacto sin dirección |
| `TELEFONO_REQUERIDO` | 400 | El teléfono no puede estar vacío. | Contacto sin teléfono |
| `PESO_INVALIDO` | 400 | El peso debe ser mayor a cero. | Consulta o evaluación con peso ≤ 0 |
| `ALTURA_INVALIDA` | 400 | La altura debe ser mayor a cero. | Consulta con altura ≤ 0 |
| `CINTURA_INVALIDA` | 400 | La cintura debe ser mayor a cero. | Medidas |
| `CADERA_INVALIDA` | 400 | La cadera debe ser mayor a cero. | Medidas |
| `IMC_INVALIDO` | 400 | El IMC debe ser mayor a cero. | Medidas |
| `MEDIDAS_REQUERIDAS` | 400 | Las medidas de la evaluación son obligatorias. | Medidas nulas |
| `HABITOS_REQUERIDOS` | 400 | Los hábitos alimenticios no pueden estar vacíos. | Anamnesis |
| `ANTECEDENTES_REQUERIDOS` | 400 | Los antecedentes clínicos no pueden estar vacíos. | Anamnesis |
| `ANAMNESIS_REQUERIDA` | 400 | La anamnesis es obligatoria. | Consulta sin anamnesis |
| `EVALUACION_ANTERIOR_REQUERIDA` | 400 | Se necesita la evaluación anterior para comparar. | `CompararConAnterior(null)` |
| `ADHERENCIA_INVALIDA` | 400 | Adherencia '{valor}' no válida. Valores permitidos: Alta, Media, Baja. | Adherencia fuera del enum |
| `ID_INVALIDO` | 400 | El identificador '{campo}' no tiene un formato válido. | Id vacío (`pacienteId`, `nutricionistaId`, `planId`) o mal formado en ruta o query (D2.1) |
| `PACIENTE_NO_ENCONTRADO` | 400 | No existe el paciente '{id}'. | Id bien formado sin paciente (D2) |
| `CONSULTA_INICIAL_YA_REGISTRADA` | 409 | El paciente ya tiene una consulta inicial registrada. | Segunda consulta |
| `PACIENTE_YA_INACTIVO` | 409 | El paciente ya está inactivo. | Desactivar dos veces |
| `PACIENTE_INACTIVO` | 409 | El paciente está inactivo y no admite esta operación. | Consulta, evaluación o cambio de nutricionista de un inactivo |
| `CONSULTA_INICIAL_REQUERIDA` | 409 | El paciente necesita una consulta inicial antes de una evaluación. | Evaluación sin consulta |
| `CANTIDAD_DE_EVENTOS_INVALIDA` | 400 | La cantidad de eventos debe estar entre 1 y 200. | `cantidad` fuera de rango (lo devuelve el controlador, no el dominio) |

**Traducción (`Api/Middleware/ExceptionHandlingMiddleware.cs`).** Es el único punto donde una excepción se vuelve respuesta HTTP: `DomainException` por `TipoError` (`Validacion` 400, `Conflicto` 409, `NoEncontrado` 400); cuerpo demasiado grande 413; `ArgumentException` o `FormatException` 400 `VALOR_INVALIDO` sin el texto de la excepción; concurrencia 409 `CONFLICTO_DE_CONCURRENCIA`; índice único o FK 409 `CONFLICTO_DE_DATOS`; truncamiento o desbordamiento 400 `DATO_FUERA_DE_RANGO`; base o broker inalcanzable 503; cualquier otra, 500 `ERROR_INTERNO` con mensaje fijo.

**Errores del framework.** `UseStatusCodePages` escribe `{codigo, mensaje}` para 404, 405, 415, etc.; `InvalidModelStateResponseFactory` convierte un `Guid` mal formado en 400 `ID_INVALIDO` (con el nombre del parámetro), un campo del cuerpo con valor ilegible en `SOLICITUD_INVALIDA` con el nombre del campo, y un cuerpo ilegible en `SOLICITUD_INVALIDA` genérico; los eventos `OnChallenge` y `OnForbidden` del JwtBearer escriben 401 `NO_AUTENTICADO` y 403 `ACCESO_DENEGADO`. No se usa 422.

## 14. Persistencia

SQL Server 2022. EF Core 8 con `Database.Migrate()` al arrancar (se desactiva con `Database:MigrarAlArrancar=false`, solo para tests con la base caída).

| Tabla | Clave | Contenido |
|---|---|---|
| `Pacientes` | `Id` (conversión a `Guid`) | Datos del paciente, `Estado` como texto (20), `Contacto_*` (owned), `ConsultaInicial_*` y `Anamnesis_*` (owned en la misma tabla, columnas nulas si no hay consulta), `FechaCreacion`, `FechaModificacion` |
| `EvaluacionesSeguimiento` | `Id`; FK `PacienteId` | Evaluación, `Adherencia` como texto (10), `Medidas_*` (owned), `PlanId`, auditoría |
| `OutboxMessages` | `Id` | `Tipo`, `RoutingKey`, `Payload`, `OcurridoEn`, `ProcesadoEn`, `Intentos` (`DEFAULT 0`), `UltimoError` (500), `FallidoEn`, `CorrelationId` (64, nulo en filas anteriores, H3); índice en `(ProcesadoEn, FallidoEn, OcurridoEn)` |
| `EventosProcesados` | `MessageId` (100) | Inbox: `RoutingKey`, `Payload`, `RecibidoEn` |
| `HistorialEntregas` | `ParadaId` | Read model de entregas (R-4): `RutaId`, `PaqueteId`, `PacienteId`, `Resultado` (20), `FechaHora`, constancia (`ConstanciaTipo` 50, `ReceptorNombre`, `UrlEvidencia`) o incidencia (`Motivo` 50, `Descripcion`, `UrlFoto`) y auditoría D8; los textos libres son `nvarchar(max)`. Índice `(PacienteId, FechaHora)` |

- **Precisión.** Peso y medidas `decimal(8,2)`, altura `decimal(5,2)`, IMC `decimal(6,2)`. Un valor fuera de la columna responde 400 `DATO_FUERA_DE_RANGO`.
- **Longitudes.** Nombre y apellido 100, identificación 30, email 200, dirección 300, teléfono 20, hábitos y antecedentes 1000, necesidades 500, observaciones 1000.
- **Auditoría (D8).** `Infrastructure/Persistence/Auditoria.cs` fija `FechaCreacion` y `FechaModificacion` en `SaveChanges` con el reloj inyectado; son propiedades sombra `datetimeoffset` y se devuelven en **-04:00** (`ZonaNegocio.EnZona`, zona `America/La_Paz`). Un cambio en una entidad hija actualiza la `FechaModificacion` de su raíz. Las columnas de la consulta inicial no tienen valor por defecto, porque la consulta es opcional.
- **Outbox (M4).** `EfOutboxWriter` agrega la fila al mismo `DbContext` que el agregado; el único `SaveChanges` guarda ambos. El `Id` de la fila es el `message_id` AMQP. `CorrelationId` toma `ContextoDeCorrelacion.Actual` (el de la petición o del mensaje consumido) o, sin contexto, uno nuevo.
- **Inbox (M5).** La fila de `EventosProcesados` se guarda en el mismo `SaveChanges` que el efecto del manejador.
- **Historial de entregas.** `ParadaId` es la clave y la asigna logística (`ValueGeneratedNever`). `HistorialEntregasStore` agrega o modifica filas trackeadas y nunca llama a `SaveChanges`. `ConstanciaTipo` y `Motivo` tienen tope de 50 (`LongitudMaximaEnum`), validado antes en `PayloadEvento` para que un valor largo vaya a la DLQ como violación de contrato y no como fallo transitorio.
- **Email no único.** No hay índice único en el email; es una decisión aceptada (ver §18, §19).
- **Concurrencia.** El modelo no define token de concurrencia (ni `rowversion`); el middleware sí traduce `DbUpdateConcurrencyException` a 409.

**Migraciones** (`Infrastructure/Migrations/`):

| Migración | Contenido |
|---|---|
| `20260814155811_InitialCreate` | Esquema inicial de `Pacientes` y `EvaluacionesSeguimiento` |
| `20261023223000_AddOutboxMessages` | Tabla `OutboxMessages` |
| `20261029025534_IntegracionModulo5` | Columna `NroIdentificacion`, columna `Payload` del Outbox, tabla `EventosProcesados` e índice por `ProcesadoEn` |
| `20261112115538_AuditoriaFechas` | Columnas de auditoría (D8); completa las filas existentes con la hora de La Paz |
| `20261212193052_OutboxTopeDeIntentos` | Columnas `Intentos`, `UltimoError` y `FallidoEn` del Outbox; el índice pasa a `(ProcesadoEn, FallidoEn, OcurridoEn)` |
| `20261212225827_AgregarCorrelationIdAlOutbox` | Columna `CorrelationId` (`nvarchar(64)`, nula) del Outbox (H3); las filas existentes quedan en null |
| `20261213115850_AgregarHistorialEntregas` | Tabla `HistorialEntregas` con su índice `(PacienteId, FechaHora)` (R-4) |
| `20261213121539_AmpliarTextosHistorialEntregas` | Receptor, descripción y URLs del historial pasan a `nvarchar(max)`; `ConstanciaTipo` a 50 |

## 15. Plan de pruebas

| Capa | Proyecto | Requiere Docker |
|---|---|---|
| Unitarias (dominio, aplicación, arquitectura, contrato de eventos, mensajería) | `MsPacientesEvaluacion.Tests` | No |
| Integración (WebApplicationFactory + SQL Server con Testcontainers) | `MsPacientesEvaluacion.IntegrationTests` | Sí, salvo `MiddlewareDeErroresTests` (marcada `[Trait("Capa","Unit")]`), `MantenedorDeRegistroTests`, `SecretoJwtTests` y las de la base caída |

xUnit y Moq; aserciones con `Assert` de xUnit (K4).

**`MsPacientesEvaluacion.Tests`**

| Carpeta | Clases | Qué cubren |
|---|---|---|
| `Domain/` | `PacienteTests`, `ConsultaInicialTests`, `AnamnesisTests`, `EvaluacionSeguimientoTests`, `DatosContactoTests`, `ValueObjectsTests`, `EvolucionMedicionesTests` | Invariantes I1–I15 del agregado, sus entidades, objetos de valor e ids tipados; tendencia de la evolución |
| `Application/` | Un `<Comando>CommandHandlerTests` por cada uno de los cinco comandos | Handlers con repositorio simulado; I13 (adherencia) |
| `Arquitectura/` | `CapasTests` | Application no referencia EF Core; Domain no referencia EF, ASP.NET, RabbitMQ ni MediatR (A1, A2) |
| `Configuracion/` | `ZonaNegocioTests` | «Hoy» y conversión a -04:00 en `America/La_Paz` (D7, D8) |
| `Contrato/` | `EventosPublicadosContractTests`, `EventosConsumidosContractTests` | Contrato de mensaje: los dos publicados serializados con `JsonEventos.Opciones`, como el outbox; los dos consumidos leídos en camelCase y snake_case, con los campos del catálogo (M7) |
| `IntegrationEvents/` | `HistorialEntregasManejadoresTests` (con el doble `HistorialEntregasStoreFalso`) | Manejadores del historial: alta con constancia o incidencia, paciente desconocido, ids ausentes o vacíos, motivo de más de 50 caracteres, parada repetida y el hecho más reciente gana |
| `Infrastructure/` | `ContextoDeCorrelacionTests`, `PoliticaDeFallosM3Tests`, `TopologiaConsumidorTests` | Formato, generación y restauración de la correlación (H3); `Clasificar` (M3); desenlace de las routing keys retiradas (`Enlazar`) |

**`MsPacientesEvaluacion.IntegrationTests`.** Contra una base real, nunca en memoria. `PacientesApiFactory` levanta el host con `RabbitMq:Habilitado=false` y un reloj fijo; `PacientesApiSinBaseFactory` simula la base caída; `TokenDePrueba` firma los tokens con el secreto de prueba; `ApiHelpers` arma clientes con rol y crea pacientes.

| Clase | Qué cubre |
|---|---|
| `Pacientes/PacientesIntegrationTests` | Alta del paciente y consulta inicial: cambio de estado, paciente inexistente y consulta repetida |
| `Pacientes/AutorizacionIntegrationTests` | Roles, pertenencia y token con varios roles (S3, S4, S8) |
| `Pacientes/ErroresIntegrationTests` | Códigos de error y `ID_INVALIDO` (D2, D2.1) |
| `Pacientes/EvolucionIntegrationTests` | Evolución y su acceso por el paciente (I15, S4) |
| `Pacientes/RespuestasIntegrationTests` | 200 con el paciente en las cinco escrituras (A5) |
| `Pacientes/AuditoriaIntegrationTests` | Fechas de auditoría en -04:00 (D8) y escritura del Outbox con el instante del reloj (M4) |
| `Pacientes/OutboxRelayIntegrationTests` | Relay: tope de intentos y `FallidoEn`, broker caído sin contar intentos, fallo que corta el lote, dos relays concurrentes, `correlation_id` de la fila o su `Id` (M4, H3) |
| `Pacientes/InboxIntegrationTests` | Mismo `MessageId` dos veces, payload no JSON, routing key sin manejador (M3, M5) |
| `Pacientes/HistorialEntregasIntegrationTests` | Entrega e inbox en una transacción, parada repetida, paciente desconocido sin efecto, eventos retirados sin manejador, incidencia con textos largos guardada completa; `GET .../entregas` propio, vacío, ajeno, inexistente e id inválido (R-4) |
| `Pacientes/SaludIntegrationTests` | `/health` 200 y 503 (H2) |
| `Pacientes/MiddlewareDeErroresTests` | Casos de D2.1 que no se provocan por HTTP (413, concurrencia, base caída, `ArgumentException`, 500), sobre el middleware sin host ni base |
| `Pacientes/CorrelacionHttpIntegrationTests` | Eco, generación y reemplazo de `X-Correlation-Id`, también en 401 y 404 (H3) |
| `Pacientes/CorrelacionMensajeriaIntegrationTests` | `CorrelationId` de la fila del outbox con y sin contexto; el consumidor lo propaga a lo que emite el manejador (H3) |
| `Seguridad/SecretoJwtTests` | Sin `Jwt:Secret` el servicio no arranca (S6, R-8) |
| `Seguridad/CredencialesRabbitMqTests` | Con el broker habilitado, sin `RabbitMq:UserName` o `Password` el servicio no arranca (S6, R-8) |
| `ServiceDiscovery/MantenedorDeRegistroTests` | Registro rehecho si Consul lo pierde, sin re-registro si sigue vigente, y sin rendirse con Consul caído (H1, R-1) |

- **Contrato.** Ningún servicio consume su HTTP (A4), así que no hay pact de proveedor que verificar; los eventos se prueban con los tests de contrato de mensaje de `Tests/Contrato/`.
- **Cobertura mínima (K4).** Un test por invariante; Outbox e Inbox con test de integración (`AuditoriaIntegrationTests`, `OutboxRelayIntegrationTests`, `InboxIntegrationTests`); un test de contrato por evento publicado (`paciente.registrado`, `evaluacion.registrada`) y por evento consumido (`entrega.confirmada`, `incidencia_entrega.registrada`).

Cómo correr (desde la carpeta del servicio):

```powershell
dotnet build
dotnet test MsPacientesEvaluacion.Tests                       # unitarias, sin Docker
dotnet test MsPacientesEvaluacion.IntegrationTests            # necesita Docker (Testcontainers)
dotnet test --filter "Capa=Unit"                              # solo las marcadas con el trait
```

## 16. Trazabilidad

| Regla | Código | Test |
|---|---|---|
| A2 (capas) | `Infrastructure/Queries/`, `CapasTests` | `Tests/Arquitectura/CapasTests.cs` |
| A5 (200 con el recurso) | `PacientesController.PacienteComoSuGet` | `IntegrationTests/Pacientes/RespuestasIntegrationTests.cs` |
| D2 (errores `{codigo, mensaje}`) | `ExceptionHandlingMiddleware`, `RespuestasDeError` | `ErroresIntegrationTests.cs`, `MiddlewareDeErroresTests.cs` |
| D2, D2.1 (`ID_INVALIDO`, 400 por no encontrado) | `Program.cs` (`InvalidModelStateResponseFactory`), `PacienteId.De` | `ErroresIntegrationTests.cs` |
| D6 (no inventar datos) | `Paciente.Registrar`, `EvaluacionSeguimiento.Registrar` | `PacienteTests.cs`, `EvaluacionSeguimientoTests.cs`, `ErroresIntegrationTests.cs` |
| I9, I10 (activo y consulta inicial requerida) | `Paciente.ExigirActivo`, `Paciente.RegistrarEvaluacion` | `PacienteTests.cs`, `ErroresIntegrationTests.cs` |
| I13 (adherencia con `TryParse` e `IsDefined`) | `RegistrarEvaluacionCommandHandler` | `RegistrarEvaluacionCommandHandlerTests.cs`, `ErroresIntegrationTests.cs` |
| I15, S4 (evolución y tendencia, visible para el paciente) | `Paciente.EvolucionDeMediciones`, `ObtenerEvolucionPacienteQueryHandler` | `EvolucionMedicionesTests.cs`, `EvolucionIntegrationTests.cs` |
| S3, S8 (roles, política por defecto, varios roles) | `PacientesController`, `Seguridad/Roles.cs`, `Program.cs` | `AutorizacionIntegrationTests.cs` |
| S4 (pertenencia por `paciente_id`) | `Seguridad/Pertenencia.cs` | `AutorizacionIntegrationTests.cs`, `EvolucionIntegrationTests.cs` |
| H2 (`/health` base y broker) | `RespuestaSalud`, `RabbitMqHealthCheck` | `SaludIntegrationTests.cs` |
| M4 (Outbox transaccional) | `EfOutboxWriter`, `OutboxPublisherBackgroundService` | `AuditoriaIntegrationTests.cs` (`RegistrarPaciente_EncolaElEventoConElInstanteDelReloj`), `OutboxRelayIntegrationTests.cs` (tope de intentos, broker caído y dos relays concurrentes) |
| H3 (`X-Correlation-Id` de punta a punta) | `ContextoDeCorrelacion`, `CorrelacionMiddleware`, `EfOutboxWriter`, `ProcesadorOutbox`, `RabbitMqEventPublisher`, `ProcesadorMensajeIntegracion`, `ConsumidorEventosIntegracion` | `ContextoDeCorrelacionTests.cs`, `CorrelacionHttpIntegrationTests.cs`, `CorrelacionMensajeriaIntegrationTests.cs`, `OutboxRelayIntegrationTests.cs` (`FilaConCorrelationId_…`, `FilaSinCorrelationId_…`) |
| M5, M6, M3 (Inbox y DLQ) | `ProcesadorMensajeIntegracion`, `ConsumidorEventosIntegracion` | `InboxIntegrationTests.cs`, `PoliticaDeFallosM3Tests.cs` |
| Historial de entregas (R-4) | `EntregaConfirmadaManejador`, `IncidenciaEntregaRegistradaManejador`, `HistorialEntregasStore`, `ObtenerEntregasPacienteQueryHandler` | `HistorialEntregasManejadoresTests.cs`, `EventosConsumidosContractTests.cs`, `HistorialEntregasIntegrationTests.cs` |
| M8, M3 (routing keys retiradas desenlazadas) | `ConsumidorEventosIntegracion.RoutingKeysRetiradas`, `Enlazar` | `TopologiaConsumidorTests.cs`, `HistorialEntregasIntegrationTests.cs` |
| H1, R-1 (registro en Consul mantenido) | `ServiceRegistration`, `MantenedorDeRegistro` | `MantenedorDeRegistroTests.cs` |
| S6, R-8 (secreto JWT obligatorio) | `Program.cs` | `SecretoJwtTests.cs` |
| S6, R-8 (credenciales de RabbitMQ obligatorias) | `Program.cs` | `CredencialesRabbitMqTests.cs` |
| D7 (reloj inyectable) | `ZonaNegocio`, `TimeProvider` en handlers y persistencia | `ZonaNegocioTests.cs`, `AuditoriaIntegrationTests.cs` |
| D8 (auditoría en -04:00) | `Auditoria.cs`, consultas con `ZonaNegocio.EnZona` | `AuditoriaIntegrationTests.cs` |

## 17. Guía de ejecución

**Variables de entorno** (doble guion bajo para anidar):

| Variable | Uso | Valor por defecto |
|---|---|---|
| `ConnectionStrings__PacientesConnection` | Cadena a SQL Server | Obligatoria, sin valor por defecto (S6, R-8): sin ella no arranca. Compose: `Server=pacientes_db,1433;Database=NurTricenterPacientes;...` (contraseña de `PACIENTES_DB_PASSWORD`); en el host, `Server=localhost,1433;...` con la misma contraseña |
| `RabbitMq__HostName`, `RabbitMq__UserName`, `RabbitMq__Password` | Broker | Compose: `rabbitmq`, `RABBITMQ_USER`, `RABBITMQ_PASSWORD` del `.env` (obligatorias). Sin valor por defecto: con `RabbitMq:Habilitado=true`, sin `UserName` o `Password` el servicio no arranca (S6, R-8); `appsettings.Development.json` trae `guest`/`guest` para `dotnet run` |
| `RabbitMq__Port` | Puerto del broker | `5672` (`appsettings.json` y `RabbitMqOptions`; el compose no lo fija) |
| `RabbitMq__Exchange`, `RabbitMq__Cola` | Exchange y cola | `nurtricenter.events`, `ms-pacientes.eventos` (`appsettings.json` y `RabbitMqOptions`) |
| `RabbitMq__Habilitado` | `false` apaga el relay y el consumidor (tests) | `true` (`RabbitMqOptions`; el compose no lo fija) |
| `Jwt__Secret`, `Jwt__Issuer`, `Jwt__Audience` | Validación del token (S6) | Compose: `JWT_SECRET` (obligatorio, sin valor por defecto: R-8), `JWT_ISSUER` y `JWT_AUDIENCE` (por defecto `nurtricenter-gateway` y `nurtricenter-api`, como en `appsettings.json`). `appsettings.json` no trae secreto: sin `Jwt:Secret` el servicio no arranca; `appsettings.Development.json` trae uno de desarrollo |
| `ServiceDiscovery__ServiceDiscoveryAddress`, `__Host`, `__Port`, `__ServiceId` | Consul | Compose: `http://consul:8500`, vacío (usa la IP del contenedor), `8080`, `pacientes`. Sin `Port` o sin `ServiceId` no se registra (los tests lo usan) |
| `ServiceDiscovery__ReRegistroSegundos` | Cada cuánto se comprueba el registro en Consul (R-1) | `10` (en el código; el compose no lo fija) |
| `Database__MigrarAlArrancar` | `false` omite las migraciones | `true` (en el código; el compose no lo fija) |

`Jwt:Secret` es obligatorio: si falta, el arranque falla con `InvalidOperationException`.

**Con Docker.** Primero tiene que estar levantada la infraestructura del grupo (Consul, RabbitMQ y gateway, red externa `nurtricenter_net`, del repositorio `ms-api-gateway`); después, desde esta carpeta:

```powershell
docker compose up -d --build
```

`docker-compose.yml` levanta `pacientes_db` (SQL Server 2022, puerto 1433, con health check) y `pacientes_api` (5144 → 8080).

**Local.** `dotnet run --project MsPacientesEvaluacion.Api`, con SQL Server de `docker compose up -d pacientes_db` (`localhost,1433`), RabbitMQ y Consul en `localhost`. Ningún `appsettings*.json` trae la cadena de conexión (S6): `ConnectionStrings__PacientesConnection` es obligatoria (con la contraseña `PACIENTES_DB_PASSWORD` del `.env`) y sin ella el servicio no arranca (`CadenaDeConexionTests`). Swagger solo en `Development`. Fuera de Docker el health check de Consul usa `host.docker.internal`.

**Migraciones.** Se aplican al arrancar. Para crear una: `dotnet ef migrations add <Nombre> --project MsPacientesEvaluacion.Infrastructure --startup-project MsPacientesEvaluacion.Api`. Nunca se usa `migrations remove` ni se borran datos.

**Pruebas e2e del sistema.** Viven en el repositorio `ms-api-gateway` (`pruebas/flujo-e2e.ps1` y la colección Postman `NUR-TRICENTER-Defensa`). Cuando cambia un endpoint de este servicio, se actualizan sus peticiones en esa colección.

## 18. Decisiones de diseño

| Decisión | Motivo |
|---|---|
| Un solo agregado `Paciente` con consulta inicial y evaluaciones como hijos | Un agregado por transacción (D3); las evaluaciones no tienen vida fuera del paciente |
| Query handlers en `Infrastructure/Queries/` | Application no usa el ORM (A2); un test de arquitectura lo vigila |
| Errores de dominio con `DomainException(codigo, mensaje, TipoError)` | Un código por caso y traducción a HTTP en un solo punto (D2) |
| «No encontrado» responde 400 | El 404 queda solo para un path inexistente (D2) |
| Escrituras devuelven el paciente como su GET | A5: el cliente no necesita una segunda llamada |
| `tipo = "CONTROL"` fijo en `evaluacion.registrada` | Solo se publica para evaluaciones de seguimiento y la consulta inicial no emite evento; contratos factura un control adicional solo sin catering activo |
| Historial de entregas como read model (R-4) | El paciente ve la constancia o la incidencia de cada entrega en su propio servicio, sin HTTP a logística (A4). Una fila por parada que refleja el hecho más reciente |
| Desenlazar al arrancar las routing keys que ya no se consumen | Los bindings de una cola durable sobreviven al despliegue; sin desenlazar, esos eventos caerían a la DLQ sin manejador (M8) |
| Registro en Consul comprobado cada 10 s y rehecho solo si falta (`MantenedorDeRegistro`) | Consul en modo `-dev` pierde los registros al reiniciarse (R-1); no se re-registra a ciegas para no reiniciar el estado del health check, y no se rinde nunca |
| Un token con varios roles queda sin rol | Igual que el gateway; evita que un rol más débil sume permisos (S8) |
| Un recurso ajeno responde igual que un rol insuficiente | No revelar si el paciente existe (D2.1: el mismo 403 `ACCESO_DENEGADO`) |
| Reloj inyectable (`TimeProvider`) y zona `America/La_Paz` | D7, D8; si el sistema no trae la base IANA, se usa un desplazamiento fijo de -4 h (Bolivia no tiene horario de verano) |
| Fechas de auditoría como propiedades sombra | El dominio no las conoce; las fija la persistencia (D8) |
| Email del paciente no único (sin índice único) | Decisión del usuario, para no migrar datos existentes |
| `AutomaticRecoveryEnabled = false` en la conexión a RabbitMQ | La reconexión la maneja el propio servicio; la recuperación automática tiene un bug de concurrencia al liberar canales |

## 19. Desviaciones conocidas

- **`CalcularImc()` sin uso.** `ConsultaInicial.CalcularImc()` existe pero ningún handler lo usa (K3: dependencia muerta, documentada aquí). El IMC de una evaluación lo envía el cliente en `imc`, y solo se valida que sea mayor a cero.
- **Sin concurrencia optimista.** El modelo no define token de concurrencia, así que dos escrituras simultáneas sobre un paciente se resuelven por última escritura; el 409 `CONFLICTO_DE_CONCURRENCIA` solo aplica si EF lo detecta.
- **Email no único.** Aceptado por el usuario (§18).
- **No modelado del caso de estudio.** La solicitud de análisis clínicos no está modelada. La evolución se calcula solo con el peso; cintura, cadera e IMC se devuelven pero no entran en la tendencia.
- **`Enum.Parse` en la persistencia.** Las conversiones de EF de `Estado` y `Adherencia` (`PacientesDbContext`) leen el texto de la columna con `Enum.Parse`. Es intencional: solo leen valores que el propio servicio escribió con `ToString()`, y un valor desconocido en la base es corrupción de datos que debe fallar fuerte. La regla «nunca `Parse`» (D2) aplica a lo que llega de afuera.
- **Tipo del evento `evaluacion.registrada`.** No existe un tipo `INICIAL` en este servicio: el único valor publicado es `CONTROL`.

## 20. Fuera de alcance

- Emisión de tokens (lo hace el gateway, `POST /auth/login`).
- Solicitud y registro de análisis clínicos.
- Planes nutricionales, contratos, facturación, calendario de entrega, producción y logística.
- Réplicas de otros datos de otros contextos (solo el historial de entregas, R-4).
- Búsqueda, paginación y filtros del listado de pacientes.
- Borrado físico de pacientes: solo existe la desactivación.
- Actualización de datos personales del paciente tras el alta.
- Corrección o anulación de una evaluación ya registrada.

## 21. Integración del Módulo 5

| Tema | Estado en este servicio |
|---|---|
| Exchange (M1) | `nurtricenter.events`, tipo topic, durable. Se declara al conectar el publicador y el consumidor |
| Cola | `ms-pacientes.eventos`, durable, enlazada a las dos routing keys consumidas (`entrega.confirmada`, `incidencia_entrega.registrada`); al declararla desenlaza las cinco retiradas (§9) |
| DLX / DLQ (M2, M3) | `nurtricenter.events.dlx` (direct, durable) y `ms-pacientes.eventos.dlq`, enlazada con la routing key `ms-pacientes.eventos`. La cola principal declara `x-dead-letter-exchange` y `x-dead-letter-routing-key`. Un fallo transitorio se reintenta una vez; un payload que viola el contrato o una `DomainException` va directo a la DLQ |
| Prefetch | 10 mensajes por consumidor |
| Outbox relay (M4) | `OutboxPublisherBackgroundService` ejecuta cada 3 s un ciclo de `ProcesadorOutbox`: en una transacción (dentro de la estrategia de ejecución de EF) toma hasta 20 pendientes (`ProcesadoEn` y `FallidoEn` nulos) ordenados por `OcurridoEn` con `UPDLOCK, READPAST, ROWLOCK`, así que con varias réplicas cada fila la publica una sola. Publisher confirms con espera de 5 s (`RabbitMqEventPublisher`, detrás de `IPublicadorOutbox`). Si el broker no responde (`AsegurarConexion`), corta el ciclo sin contar intentos. Si un mensaje falla con el broker disponible, suma un intento, guarda `UltimoError` y corta el lote para conservar el orden; al décimo intento marca `FallidoEn`, lo registra como error y sigue con el siguiente. `message_id` es el `Id` de la fila; `correlation_id` es `CorrelationId` de la fila o, si es null (fila anterior a H3), el mismo `Id` |
| Inbox (M5) | `EventosProcesados` por `MessageId`, guardado en el mismo `SaveChanges` que el efecto; manejadores idempotentes (M6) |
| Reconexión | El bucle del consumidor reconecta solo cada 5 s; la conexión se reabre si se cayó |
| JWT (S2, S6) | `AddJwtBearer` valida emisor, audiencia, vida y firma con `Jwt:Secret`, `Jwt:Issuer`, `Jwt:Audience`; `ClockSkew` de 30 s; `MapInboundClaims = false`; `RoleClaimType = "rol"` |
| Roles y pertenencia (S3, S4, S8) | Roles por acción, `FallbackPolicy` autenticada, claim `paciente_id`, un solo rol |
| Consul (H1) | `ServiceRegistration` (servicio en segundo plano) registra la instancia como `pacientes` con id `pacientes-<host>-<puerto>`, sin bloquear el arranque; `MantenedorDeRegistro` comprueba cada `ServiceDiscovery:ReRegistroSegundos` (10) que el registro siga en el agente y lo rehace si falta, sin límite de intentos (R-1). Al apagarse detiene el mantenimiento y se da de baja; check HTTP a `/health` cada 5 s con timeout de 3 s (R-12), `DeregisterCriticalServiceAfter` de 1 min; etiquetas `nurtricenter` y `dotnet` |
| `/health` (H2) | Base y broker, 200 o 503, cuerpo único `{estado, componentes[]}` |
| Correlación (H3) | `CorrelacionMiddleware`, primero del pipeline: valida o genera `X-Correlation-Id`, lo establece en `ContextoDeCorrelacion` (`AsyncLocal`) y lo devuelve en toda respuesta. Outbox con columna `CorrelationId`; el relay la publica como propiedad AMQP `correlation_id`; el consumidor la toma del mensaje. Logs con scope `CorrelationId` (`Logging:Console:FormatterName = simple` y `Logging:Console:FormatterOptions:IncludeScopes = true`). No hay jobs programados que escriban en el outbox |
| Reloj (D7) | `TimeProvider` inyectado; «hoy» en `America/La_Paz` (`ZonaNegocio`); sin `DateTime.Now` en la lógica |
| Estilo de los eventos (M7) | Publica camelCase; consume camelCase o snake_case (`PayloadEvento`) |
| Cobertura de eventos (M8) | Los dos consumidos tienen efecto (historial de entregas, R-4); los dos publicados tienen consumidor con efecto en contratos |

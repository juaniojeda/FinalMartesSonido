# Guardianes del Umbral

Una sección jugable para explorar ruinas, seguir a **Lumbre**, una luz voladora, y liberar tres guardianes. El recorrido alterna un bosque con senderos alrededor de una isla de raíces, una cripta cubierta con pasos alternados y un santuario exterior elevado bajo la lluvia. Es una base de level design y gameplay para continuar desarrollando, no un juego terminado.

## Abrir y jugar

Abrí `Assets/GuardianesDelUmbral/Scenes/GuardianesDelUmbral.unity`, o usá **Guardianes → Abrir nivel**, y presioná **Play**. La escena utiliza el HDRP configurado en este proyecto y los modelos de `Assets/ScansFactory/RuinedCrypt`.

| Control | Acción |
|---|---|
| WASD o flechas | Caminar |
| Mouse | Mirar |
| Shift | Correr |
| Espacio | Salto corto |
| E | Interactuar con el objeto que estás mirando |
| Mantener E | Liberar al último guardián |
| Esc | Liberar o recuperar el cursor |
| Clic en Game | Recuperar el control cuando el cursor está libre |
| R, en la pantalla final | Reiniciar el recorrido |

Acercate al núcleo luminoso del objeto hasta ver el mensaje de interacción. No se interactúa a través de las paredes. El alcance inicial es 3,4 m. Lumbre espera si te alejás y se detiene junto a las interacciones pendientes; además, el HUD muestra el objetivo actual.

## Recorrido y mecánicas

| Zona | Guardián | Objetivo y cambio en el recorrido |
|---|---|---|
| **Bosque de las Brasas**, exterior | **Aren · guardián de la brasa** | Rodear las raíces por los dos senderos y recuperar tres brasas con E. Después, interactuar con Aren. Se abre el acceso a la cripta. |
| **Cripta de los Ecos**, interior | **Nara · guardiana del eco** | Encender los sellos **I → II → III**. Las marcas sobre los pedestales indican el orden. Equivocarse apaga los sellos y devuelve la guía al primero. Después, liberar a Nara. Se abre la salida al santuario. |
| **Santuario del Alba**, exterior lluvioso | **Elian · guardián del alba** | Restaurar los tres faroles bajo sus pequeñas cubiertas, en cualquier orden. Después, mirar el núcleo del guardián y mantener E durante 3 segundos. Soltar E reduce el progreso; dejar de mirarlo lo reinicia. Seguir a Lumbre e interactuar con **Regresar la luz al umbral** para terminar. |

```mermaid
flowchart LR
    A[Entrada al jardín] --> B[Reunir 3 brasas]
    B --> C[Liberar a Aren]
    C --> D[Cripta: sellos I → II → III]
    D --> E[Liberar a Nara]
    E --> H[Santuario lluvioso: restaurar 3 faroles]
    H --> F[Altar exterior: sostener la luz de Elian]
    F --> G[Umbral final]
```

El jardín enseña movimiento e interacción con pequeños recorridos laterales. La cripta concentra la atención en una secuencia y cambia la escala, la luz y el encierro. La salida recupera la vista del cielo y revela el altar elevado. Los dos umbrales organizan la progresión entre zonas.

## Editar el nivel

Hacé los cambios **fuera de Play** y guardá la escena. Los objetos están guardados en la escena y se pueden mover normalmente; el escenario no se genera durante la partida. Las instancias de arte conservan su relación con los prefabs originales.

La jerarquía está organizada así:

- `00 · ATMÓSFERA — HDRP, sin audio`: luces y Volume global. El perfil está en `Settings/Atardecer del umbral.asset`.
- `01 · JARDÍN DE LAS BRASAS — exterior`: senderos, ruinas, brasas y Aren.
- `02 · CRIPTA DE LOS ECOS — interior`: arquitectura cubierta, sellos y Nara.
- `03 · SANTUARIO DEL ALBA — exterior`: escalones, plataforma, Elian y salida final.
- `04 · BOSQUE Y LÍMITES`: terreno, vegetación y contención del recorrido.
- `05 · JUGABILIDAD Y GUÍA`: director del nivel, jugador, punto inicial, barreras y ruta de Lumbre.
- `06 · VEGETACIÓN Y DETALLES`: árboles, sotobosque, escombros y adaptación de exposición al interior.
- `07 · FUEGO Y LUZ EN MOVIMIENTO`: braseros visuales, partículas y apoyos de los arcos.
- `08 · REDISEÑO DE BIOMAS`: nuevos senderos, vegetación, tabiques, faroles, zonas climáticas, lluvia y navegación.

En **Jugador → GuardianPlayer**, ajustá `walkSpeed`, `sprintSpeed`, `mouseSensitivity` y `jumpHeight`. La cámara **Mirada** tiene un campo de visión inicial de 70°. El objeto **Inicio · mirar hacia las ruinas** define la posición y orientación iniciales.

En **05 · JUGABILIDAD Y GUÍA → GuardianLevel**, ajustá:

| Campo | Valor inicial | Función |
|---|---:|---|
| `interactionDistance` | 3,4 | Distancia máxima para interactuar |
| `guardianHoldSeconds` | 3 | Tiempo de la liberación final |
| `guideSpeed` | 4,8 | Velocidad de Lumbre |
| `guideWaitDistance` | 9 | Distancia a la que Lumbre espera al jugador |

El texto de ayuda de la liberación final usa la duración configurada en `guardianHoldSeconds`.

Cada objeto interactivo tiene **GuardianInteractable**. `kind` distingue brasa (`Memory`), sello (`Sequence`), guardián (`Guardian`) y salida (`Exit`). `stage` vale 0 para el jardín, 1 para la cripta, 2 para el altar y 3 para la salida. `order` de los sellos es **0, 1, 2**, aunque se presentan como I, II y III. `displayName` controla el nombre visible; `visual`, `glow` y `captivity` enlazan el núcleo, su luz y el vínculo que desaparece al liberar.

La lista `interactions` del director debe incluir los interactivos del nivel. Los tres guardianes, las tres brasas y los tres sellos están contemplados explícitamente por la lógica actual: cambiar esas cantidades requiere adaptar `GuardianLevel.cs`, además de la escena.

Los puntos de paso de **Guía renovada** se asignan en `guidePoints`: el orden de la lista define el recorrido, `stage` indica la etapa y `waitFor` hace esperar hasta resolver una interacción. Lumbre calcula un camino por NavMesh alrededor de paredes y raíces, y se detiene ante barreras cerradas. Si movés un altar, mové también su punto de guía. Si cambiás obstáculos, volvé a hornear el componente **NavMeshSurface** de **Navegación de la guía**.

Los faroles usan `InteractionKind.Ward`, `stage=2` y `order=0,1,2`. La liberación final requiere `WardCount=3`. Su orden de activación es libre.

## Biomas y lluvia

Los volúmenes **GuardianBiomeZone** distinguen bosque, cripta y santuario. La zona física determina la etiqueta del HUD, independientemente del avance de la misión. **RainBiomeController** activa gradualmente la lluvia al entrar en el santuario y la corta al salir. Bajo un farol, las gotas chocan con el techo mientras sigue lloviendo alrededor. La cripta queda seca inmediatamente. Las gotas se mantienen dentro del área final.

Para ajustar el clima, editá `fadeSeconds`, `maxEmission`, el ParticleSystem y las dimensiones de las zonas dentro de `08`. La cripta tiene mayor prioridad donde se superponen volúmenes. El cielo físico y las nubes están en el Volume global; el santuario tiene un Volume local más frío. Bloom, luces y emisivos se redujeron para evitar deslumbrar.

## Guardianes Ent

Se integró la versión Unity de **Pack of tree ents**, de SAN 3D Art, desde la biblioteca de Fab. Aren usa **Oak**, Nara **Birch** y Elian **Spruce**. El paquete completo está en `Assets/PackOfTreeEnts`; se aplicaron sus materiales oficiales HDRP. La variante Birch necesita el material `Assets/TreeEntBirch/Materials/M_TreeEntBirch_Leafs.mat`, porque el paquete HDRP usa un nombre distinto para las hojas.

Los guardianes de esta escena usan controllers propios en `Animations/GuardianEnts`, con Idle1 en bucle. Los controllers de demostración originales recorren ataques y otras animaciones automáticamente; no se usan en el nivel. Los núcleos interactivos y los vínculos de cautiverio permanecen separados del modelo para poder ajustar el arte sin romper la mecánica.

Los binarios nuevos del paquete están contemplados por `.gitattributes` para Git LFS. Esta iteración no publica ni hace push al repositorio.

Las barreras **Sello del umbral · se abre al liberar** se asignan en `gates`: primero la entrada de la cripta, luego su salida. Se elevan al liberar a Aren y Nara. Si cambiás la arquitectura, conservá una transición transitable y evitá que el jugador pueda rodear estas barreras.

## Alcance y siguiente etapa

Esta sección incluye exploración en primera persona, tres mecánicas de liberación, guía visual, progresión por puertas, mensajes de objetivo y reinicio al finalizar. No incluye combate, enemigos, guardado persistente ni una campaña completa.

**Wwise queda para una etapa posterior.** `Stage`, `FreedCount`, `MemoryCount`, `SequenceCount`, `WardCount` y `Completed` exponen el estado del gameplay. El controlador climático expone `CurrentBiome`, `CurrentAreaName`, `RainIntensity` e `IsSheltered`. Son datos disponibles para diseñar después ambientes, transiciones y música; todavía no son parámetros ni eventos de Wwise y no se envían a ningún motor de audio.

La escena nueva se crea sin AudioSources ni clips asignados directamente. La cámara conserva un AudioListener para la futura integración. En esta entrega no se implementan eventos, bancos, playlists ni llamadas de Wwise; tampoco se exportan los sonidos a WAV todavía, porque el alcance actual es el level design.

## Comprobar cambios propios

Se validó en Play el rediseño completo: 74 checkpoints con movimiento de CharacterController, foco real sobre las interacciones, navegación alrededor de obstáculos, rechazo de la liberación prematura, error y reinicio de los sellos, apertura de puertas, escalinata, tres biomas, lluvia localizada, refugios sin gotas bajo el techo, faroles en orden III → I → II, mantener E durante 3 segundos, final y reinicio. El reporte local está en `CodexBackups/GuardianBiomePlayCheck.txt` (PASS). Los anteriores reportes se conservan como historial.

**Guardianes → Verificar escena** produce una auditoría estructural en `CodexBackups/GuardianAudit.txt`: scripts faltantes, materiales inválidos, fuentes/listeners de audio e interacciones. Esa auditoría no sustituye recorrer el nivel en Play: después de mover arquitectura o puntos de guía, comprobá las tres liberaciones, ambos accesos, la llegada al final y el reinicio.

**Guardianes → Crear nivel por primera vez** es una herramienta de construcción inicial. Si la escena ya existe, se detiene para no sobrescribir las ediciones. Para continuar trabajando, abrí y editá la escena existente.

# Música del Concilio del Alba

**Un solo Play al encender el altar.** El piano acompaña a Elian hasta el portal. Los guardianes suman pulso, arpa y cuerdas. Reservá la melodía para el momento en que la guía queda libre. Así la luz tiene una voz propia por primera vez.

Esta es una propuesta para montar en Wwise. Los eventos y estados de audio son sugerencias. Las marcas de Unity ya están expuestas en el Inspector y quedaron libres para que las conectes.

## Qué entra en cada momento

Usá un grupo de estados global llamado `Alba`. Cada columna indica el volumen de una pista en dB para ese estado, con el volumen base de las pistas en 0 dB. **—** equivale a −96 dB. Los números corresponden al sufijo `Stem01` a `Stem06` de los WAV.

| Marca en Unity | Estado | 01 Pad y piano | 02 Piano | 03 Arpa | 04 Percusión | 05 Cuerdas | 06 Melodía |
|---|---|---:|---:|---:|---:|---:|---:|
| `onJourneyReset` | Reposo | — | — | — | — | — | — |
| `onAltarLit` | Altar | −4,5 | — | — | — | — | — |
| `onElianFreed` | Promesa | −4,5 | −15,5 | — | — | — | — |
| `onPortalCrossed` | Umbral | −4,5 | −9,5 | — | — | — | — |
| `onAren` | Aren | −4,5 | −9,5 | — | −5 | — | — |
| `onNara` | Nara | −4,5 | −9,5 | −5 | −5 | — | — |
| `onElian` | Elian | −4,5 | −9,5 | −5 | −5 | −9,5 | — |
| `onWispReleased` | Vuelo | −4,5 | −9,5 | −5 | −5 | −9,5 | −9,5 |

El piano aparece cuando terminás de mantener **E** durante 2,1 s y sube 6 dB con el cruce. La percusión de Aren tiene golpes espaciados. Si se pierde entre los efectos, bajá el ambiente 2 o 3 dB mientras habla. Con las seis pistas sumadas a estos niveles, medí un pico de **−6,6 dBFS** antes de los buses y efectos. Ajustá el conjunto en el bus `Musica` del proyecto, que responde al control **Música** del Lobby y de la pausa con **ESC**. **General** ajusta la mezcla completa y **Efectos** incluye ambiente, reverberación, voces, pasos y acciones. Los tres parámetros globales son `Volumen_Master`, `Volumen_Musica` y `Volumen_SFX`.

## Cómo preparar el bucle

1. En un `Music Playlist Container` en bucle infinito, creá **un Music Segment** con seis `Music Tracks` normales. Importá los archivos **02 a 07** de la carpeta `Stems` de *Demo Ambient Music* de Jean Carlos Gomes. El 01 es la mezcla de referencia. Alineá todos los clips en cero y desactivá la selección aleatoria.
2. Usá **50 BPM, 4/4, sol menor**. Cada pulso dura 1,2 s y cada compás 4,8 s. Cada WAV estéreo de 48 kHz y 24 bits tiene 3.686.400 muestras por canal. Poné el `Entry Cue` en **0,000 s** y el `Exit Cue` en **76,800 s** al terminar el compás 16. Conservá los silencios iniciales. En `Stem06` aplicá un fundido de salida de 80 ms dentro del clip para suavizar la cola que llega hasta el borde.
3. En `States` de cada pista, asigná `Alba` a `Voice Volume` según la tabla. Hacé el cambio al recibir la marca con una transición de 0,6 s, o de 1,2 s para las cuerdas. Ajustá la transición inicial a Altar a cero y aplicá el fundido de entrada de 1,2 s en el Play. Mantené las pistas inaudibles avanzando en sincronía con `Continue to play`. La [guía de música interactiva de Audiokinetic](https://www.audiokinetic.com/download/documents/WwiseProjectAdventure_en.pdf#page=152) describe el montaje de pistas en un segmento.

## Dónde encontrar cada marca

En `GuardianesDelUmbral.unity`, seleccioná **05 · JUGABILIDAD Y GUÍA** y abrí `GuardianLevel`. Ahí están las marcas del altar, la liberación de Elian, el cruce y el reinicio. En `ConcilioDelAlba.unity`, seleccioná **Concilio del Alba** y abrí `GuardianFinale` para los tres parlamentos, la liberación de Lumbre y el amanecer.

La cámara, el jugador y el nivel principal permanecen cargados. Al cruzar, el velo dura 1,2 s. La marca `onPortalCrossed` se emite cuando el Concilio ya está cargado. El plano de presentación dura 3,6 s antes de que hable Aren. El tiempo de lectura de cada diálogo queda en manos del jugador.

## Conexión desde el Inspector

- **GuardianLevel**. Cargá el banco con los eventos antes del altar. En un emisor 2D que permanezca activo en la escena principal, configurá `AkEvent` con `Play_Alba` apuntando al contenedor. En `onAltarLit` llamá primero al estado Altar y después al Play. Dejale el mismo emisor al cruzar el portal.
- **GuardianLevel y GuardianFinale**. Para cada estado, agregá un `AkState` en la escena que emite la marca y elegí el valor de la tabla. Quitá el disparador automático `Start` de los componentes y enlazá cada marca con `HandleEvent(GameObject)` del componente correspondiente. Dejá `Use Other Object` apagado. El estado es global, así que los componentes de `ConcilioDelAlba` pueden actuar sobre la música de la escena principal desde sus propios objetos.
- **Cierre**. En `onDawn`, dispará un evento `Stop_Alba` con alcance global que detenga únicamente ese contenedor en 2,4 s. Para `onJourneyReset`, usá `Stop(150)` del `AkEvent` original y volvé a Reposo. El próximo altar volverá a fijar el estado antes del Play.

## Prueba para el final

Para ensayar en Unity, dale Play al Lobby, elegí Jugar y esperá a que aparezca el bosque. Antes de hablar con Aren, apretá **ESC** para soltar el mouse y elegí **Guardianes → Ensayar el Concilio en Play** en la barra superior. También está disponible en el menú de tres puntos de `GuardianLevel`. Se disparan juntas las dos primeras marcas para adelantar el recorrido. Usá la partida normal para medir la separación entre el altar y Elian.

Dejá pasar más de 76,8 s frente al portal y después avanzá cada diálogo apenas se habilite **E / Espacio** a los 2,4 s. Repetí leyendo despacio. El pulso debe continuar y el Profiler debe mostrar un solo `Play_Alba` por recorrido.

Desde `onWispReleased`, el impulso llega a los **2,4 s**, el ascenso termina a los **7,2 s** con el estallido de Lumbre (`onDawn`). Durante los 2,4 s siguientes la pantalla se funde a blanco. A los **9,6 s** se emite `onJourneyReset` y se carga el menú principal automáticamente. La melodía respira entre 0 y 2,4 s y vuelve a entrar alrededor de 40,8 s en el WAV. Como cada jugador lee a su ritmo, el cambio de estado puede caer en una pausa. Para marcar el impulso de forma exacta, sumá un destello sonoro breve de la guía a los 2,4 s del vuelo y mantené la melodía en su posición musical.
